using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models;

namespace ExamSystem.Web.Controllers;

[Authorize(Roles = "Teacher")]
public class EnrollmentController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager) : Controller
{
    private const long MaxCsvBytes = 2 * 1024 * 1024; // 2 MB is plenty for a class list

    // GET: /Enrollment/Manage/5  (5 is the exam id)
    public async Task<IActionResult> Manage(int id)
    {
        var exam = await GetOwnedExamAsync(id);
        if (exam == null)
        {
            return NotFound();
        }

        var enrollments = await db.ExamEnrollments
            .Where(e => e.ExamId == id)
            .OrderBy(e => e.StudentEmail)
            .ThenBy(e => e.RegistrationNumber)
            .ToListAsync();

        var model = new ManageEnrollmentViewModel
        {
            ExamId = exam.Id,
            ExamTitle = exam.Title,
            EnrollmentRestricted = exam.EnrollmentRestricted,
            Enrollments = enrollments.Select(e => new EnrollmentRowViewModel
            {
                Email = e.StudentEmail,
                RegistrationNumber = e.RegistrationNumber
            }).ToList()
        };

        return View(model);
    }

    // POST: /Enrollment/Save
    // Replaces the entire enrolled list for this exam in one go, from pasted text.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int examId, bool enrollmentRestricted, string? emailList)
    {
        var exam = await GetOwnedExamAsync(examId);
        if (exam == null)
        {
            return NotFound();
        }

        exam.EnrollmentRestricted = enrollmentRestricted;

        // Pasted text is treated as emails only — reg-number enrollment is CSV-only,
        // since a bare list of numbers pasted as text would be ambiguous to parse.
        var newEmails = (emailList ?? string.Empty)
            .Split(new[] { '\n', '\r', ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(e => e.ToLowerInvariant())
            .Distinct()
            .ToList();

        await ReplaceEnrollmentsAsync(examId, newEmails.Select(e => (Email: (string?)e, RegNumber: (string?)null)).ToList());

        await db.SaveChangesAsync();

        TempData["Success"] = $"Enrollment list updated — {newEmails.Count} student(s).";
        return RedirectToAction(nameof(Manage), new { id = examId });
    }

    // POST: /Enrollment/UploadCsv
    // Replaces the entire enrolled list for this exam from an uploaded class-list CSV.
    // Expected columns (header row required): Email, RegistrationNumber — either column
    // may be blank per row, but at least one of the two must be present to keep that row.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxCsvBytes + 4096)]
    public async Task<IActionResult> UploadCsv(int examId, bool enrollmentRestricted, IFormFile? csvFile)
    {
        var exam = await GetOwnedExamAsync(examId);
        if (exam == null)
        {
            return NotFound();
        }

        if (csvFile == null || csvFile.Length == 0)
        {
            TempData["Error"] = "Choose a CSV file first.";
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        if (csvFile.Length > MaxCsvBytes)
        {
            TempData["Error"] = "That file is too large. Keep it under 2 MB.";
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        List<(string? Email, string? RegNumber)> parsed;
        try
        {
            parsed = await ParseCsvAsync(csvFile);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        if (parsed.Count == 0)
        {
            TempData["Error"] = "No usable rows found in that file. Each row needs an Email, a RegistrationNumber, or both.";
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        exam.EnrollmentRestricted = enrollmentRestricted;

        await ReplaceEnrollmentsAsync(examId, parsed);

        await db.SaveChangesAsync();

        TempData["Success"] = $"Enrollment list updated from file — {parsed.Count} student(s).";
        return RedirectToAction(nameof(Manage), new { id = examId });
    }

    // Shared by both Save and UploadCsv: clears the exam's existing enrollment rows
    // and inserts the new set. Doesn't call SaveChangesAsync itself, so the caller
    // can set other fields (like EnrollmentRestricted) in the same unit of work.
    private async Task ReplaceEnrollmentsAsync(int examId, List<(string? Email, string? RegNumber)> rows)
    {
        var existing = await db.ExamEnrollments.Where(e => e.ExamId == examId).ToListAsync();
        db.ExamEnrollments.RemoveRange(existing);

        // A row with neither value is meaningless and dropped rather than stored as an empty row.
        foreach (var row in rows.Where(r => !string.IsNullOrWhiteSpace(r.Email) || !string.IsNullOrWhiteSpace(r.RegNumber)))
        {
            db.ExamEnrollments.Add(new ExamEnrollment
            {
                ExamId = examId,
                StudentEmail = string.IsNullOrWhiteSpace(row.Email) ? null : row.Email.Trim().ToLowerInvariant(),
                RegistrationNumber = string.IsNullOrWhiteSpace(row.RegNumber) ? null : row.RegNumber.Trim()
            });
        }
    }

    // A deliberately small, dependency-free CSV reader: no external library needed for
    // a two-column class list with no embedded commas or quoted fields expected.
    // Header row is required; column order doesn't matter, matched by name.
    private static async Task<List<(string? Email, string? RegNumber)>> ParseCsvAsync(IFormFile file)
    {
        using var reader = new StreamReader(file.OpenReadStream());

        var headerLine = await reader.ReadLineAsync();
        if (headerLine == null)
        {
            throw new InvalidOperationException("The file is empty.");
        }

        var headers = headerLine.Split(',').Select(h => h.Trim()).ToList();
        var emailIndex = headers.FindIndex(h => string.Equals(h, "Email", StringComparison.OrdinalIgnoreCase));
        var regIndex = headers.FindIndex(h => string.Equals(h, "RegistrationNumber", StringComparison.OrdinalIgnoreCase));

        if (emailIndex == -1 && regIndex == -1)
        {
            throw new InvalidOperationException("The file needs a header row with an 'Email' and/or 'RegistrationNumber' column.");
        }

        var rows = new List<(string?, string?)>();

        string? line;
        while ((line = await reader.ReadLineAsync()) != null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var cells = line.Split(',');

            string? email = emailIndex != -1 && emailIndex < cells.Length ? cells[emailIndex].Trim() : null;
            string? reg = regIndex != -1 && regIndex < cells.Length ? cells[regIndex].Trim() : null;

            rows.Add((email, reg));
        }

        return rows;
    }

    private async Task<Exam?> GetOwnedExamAsync(int id)
    {
        var teacherId = userManager.GetUserId(User)!;
        return await db.Exams.FirstOrDefaultAsync(e => e.Id == id && e.TeacherId == teacherId);
    }
}