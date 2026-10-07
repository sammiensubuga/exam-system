using System.Globalization;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models;
using ExamSystem.Web.Services;

namespace ExamSystem.Web.Controllers;

[Authorize(Roles = "Teacher")]
public class ExamsController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager,
    IBlobStorageService blobStorage) : Controller
{
    private const long MaxPaperBytes = 10 * 1024 * 1024;      // 10 MB per paper
    private const long MaxRequestBytes = 12 * 1024 * 1024;    // a little headroom for the rest of the form

    // Papers live in a private Blob Storage container, not under wwwroot, so nobody
    // can fetch them by URL. They are only ever served through the Paper action below,
    // which issues a short-lived SAS link.
    private const string PapersContainer = "papers";

    // GET: /Exams
    public async Task<IActionResult> Index()
    {
        var teacherId = userManager.GetUserId(User)!;

        var exams = await db.Exams
            .Where(e => e.TeacherId == teacherId)
            .OrderByDescending(e => e.StartsAt)
            .ToListAsync();

        return View(exams);
    }

    // GET: /Exams/Create
    public IActionResult Create()
    {
        return View(new ExamViewModel());
    }

    // POST: /Exams/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<IActionResult> Create(ExamViewModel model)
    {
        ValidateDates(model);

        var paperError = await ValidatePaperAsync(model.Paper);
        if (paperError != null)
        {
            ModelState.AddModelError(nameof(model.Paper), paperError);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var teacherId = userManager.GetUserId(User)!;

        var exam = new Exam
        {
            Title = model.Title,
            Description = model.Description,
            TeacherId = teacherId,
            AccessCode = model.AccessCode,
            DurationMinutes = model.DurationMinutes,
            StartsAt = ResolveUtc(model.StartsAtUtc, model.StartsAt),
            EndsAt = ResolveUtc(model.EndsAtUtc, model.EndsAt),
            ProctoringEnabled = model.ProctoringEnabled,
            SeverityThreshold = model.SeverityThreshold,
            IsPublished = false,
            ResultsReleased = false
        };

        string? savedPaper = null;
        if (model.Paper is { Length: > 0 })
        {
            savedPaper = await SavePaperAsync(model.Paper);
            exam.PaperPath = savedPaper;
            exam.PaperFileName = CleanFileName(model.Paper.FileName);
        }

        db.Exams.Add(exam);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsAccessCodeViolation(ex))
        {
            await DeletePaperFileAsync(savedPaper);
            ModelState.AddModelError(nameof(model.AccessCode), "That access code is already in use. Choose a different one.");
            return View(model);
        }
        catch
        {
            await DeletePaperFileAsync(savedPaper); // don't leave an orphaned blob behind
            throw;
        }

        return RedirectToAction(nameof(Index));
    }

    // GET: /Exams/Edit/5
    public async Task<IActionResult> Edit(int id)
    {
        var exam = await GetOwnedExamAsync(id);
        if (exam == null)
        {
            return NotFound();
        }

        var model = new ExamViewModel
        {
            Id = exam.Id,
            Title = exam.Title,
            Description = exam.Description,
            AccessCode = exam.AccessCode,
            DurationMinutes = exam.DurationMinutes,
            StartsAt = exam.StartsAt,
            EndsAt = exam.EndsAt,
            // Carries the real stored instant to the browser so exam-form.js can convert
            // it to this teacher's own local time for display, instead of showing the
            // server's clock (UTC on Azure) as if it were local.
            StartsAtUtc = DateTime.SpecifyKind(exam.StartsAt, DateTimeKind.Utc).ToString("o"),
            EndsAtUtc = DateTime.SpecifyKind(exam.EndsAt, DateTimeKind.Utc).ToString("o"),
            ProctoringEnabled = exam.ProctoringEnabled,
            SeverityThreshold = exam.SeverityThreshold,
            PaperFileName = exam.PaperFileName
        };

        return View(model);
    }

    // POST: /Exams/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<IActionResult> Edit(int id, ExamViewModel model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        var exam = await GetOwnedExamAsync(id);
        if (exam == null)
        {
            return NotFound();
        }

        // Display-only: always taken from the database, never from the posted form.
        model.PaperFileName = exam.PaperFileName;

        ValidateDates(model);

        var paperError = await ValidatePaperAsync(model.Paper);
        if (paperError != null)
        {
            ModelState.AddModelError(nameof(model.Paper), paperError);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        exam.Title = model.Title;
        exam.Description = model.Description;
        exam.AccessCode = model.AccessCode;
        exam.DurationMinutes = model.DurationMinutes;
        exam.StartsAt = ResolveUtc(model.StartsAtUtc, model.StartsAt);
        exam.EndsAt = ResolveUtc(model.EndsAtUtc, model.EndsAt);
        exam.ProctoringEnabled = model.ProctoringEnabled;
        exam.SeverityThreshold = model.SeverityThreshold;

        var oldPaper = exam.PaperPath;
        string? newPaper = null;

        if (model.Paper is { Length: > 0 })
        {
            newPaper = await SavePaperAsync(model.Paper);
            exam.PaperPath = newPaper;
            exam.PaperFileName = CleanFileName(model.Paper.FileName);
        }
        else if (model.RemovePaper)
        {
            exam.PaperPath = null;
            exam.PaperFileName = null;
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsAccessCodeViolation(ex))
        {
            await DeletePaperFileAsync(newPaper);
            ModelState.AddModelError(nameof(model.AccessCode), "That access code is already in use. Choose a different one.");
            return View(model);
        }
        catch
        {
            await DeletePaperFileAsync(newPaper);
            throw;
        }

        // The database now points at the new state, so the old blob can go.
        if (oldPaper != null && oldPaper != exam.PaperPath)
        {
            await DeletePaperFileAsync(oldPaper);
        }

        return RedirectToAction(nameof(Index));
    }

    // GET: /Exams/Delete/5
    public async Task<IActionResult> Delete(int id)
    {
        var exam = await GetOwnedExamAsync(id);
        if (exam == null)
        {
            return NotFound();
        }

        return View(exam);
    }

    // POST: /Exams/Delete/5
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var exam = await GetOwnedExamAsync(id);
        if (exam == null)
        {
            return NotFound();
        }

        var paper = exam.PaperPath;

        db.Exams.Remove(exam);
        await db.SaveChangesAsync();

        await DeletePaperFileAsync(paper);

        return RedirectToAction(nameof(Index));
    }

    // POST: /Exams/Publish/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(int id)
    {
        var exam = await GetOwnedExamAsync(id);
        if (exam == null)
        {
            return NotFound();
        }

        if (!await db.Questions.AnyAsync(q => q.ExamId == id))
        {
            TempData["Error"] = "Add at least one question before publishing this exam.";
            return RedirectToAction(nameof(Index));
        }

        if (exam.EndsAt <= DateTime.UtcNow)
        {
            TempData["Error"] = "This exam's window has already ended. Edit the dates before publishing.";
            return RedirectToAction(nameof(Index));
        }

        exam.IsPublished = true;
        await db.SaveChangesAsync();

        TempData["Success"] = $"\"{exam.Title}\" is published. Students can enter it with the code {exam.AccessCode}.";
        return RedirectToAction(nameof(Index));
    }

    // POST: /Exams/Unpublish/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unpublish(int id)
    {
        var exam = await GetOwnedExamAsync(id);
        if (exam == null)
        {
            return NotFound();
        }

        // Pulling an exam after students have started would strand their attempts.
        if (await db.Attempts.AnyAsync(a => a.ExamId == id))
        {
            TempData["Error"] = "Students have already started this exam, so it can't be unpublished.";
            return RedirectToAction(nameof(Index));
        }

        exam.IsPublished = false;
        await db.SaveChangesAsync();

        TempData["Success"] = $"\"{exam.Title}\" is back to draft.";
        return RedirectToAction(nameof(Index));
    }

    // GET: /Exams/Paper/5  (teacher's own paper only; students get their own action in step 5)
    public async Task<IActionResult> Paper(int id)
    {
        var exam = await GetOwnedExamAsync(id);
        if (exam?.PaperPath == null)
        {
            return NotFound();
        }

        try
        {
            var url = await blobStorage.GetDownloadUrlAsync(PapersContainer, exam.PaperPath, TimeSpan.FromMinutes(5));
            return Redirect(url);
        }
        catch (FileNotFoundException)
        {
            return NotFound();
        }
    }

    // ---- Ownership ----

    // Loads an exam only if it belongs to the current teacher. Every action that touches
    // a specific exam goes through this, so changing the id in the URL gets a 404.
    private async Task<Exam?> GetOwnedExamAsync(int id)
    {
        var teacherId = userManager.GetUserId(User)!;
        return await db.Exams.FirstOrDefaultAsync(e => e.Id == id && e.TeacherId == teacherId);
    }

    // ---- Validation ----

    private void ValidateDates(ExamViewModel model)
    {
        if (model.EndsAt <= model.StartsAt)
        {
            ModelState.AddModelError(nameof(model.EndsAt), "End time must be after the start time.");
        }
        else if ((model.EndsAt - model.StartsAt).TotalMinutes < model.DurationMinutes)
        {
            ModelState.AddModelError(nameof(model.EndsAt), "The window between start and end must be at least as long as the duration.");
        }
    }

    // Checks the file itself, not just its name: a renamed .exe would pass an extension check.
    private static async Task<string?> ValidatePaperAsync(IFormFile? file)
    {
        if (file == null || file.Length == 0)
        {
            return null; // the paper is optional
        }

        if (file.Length > MaxPaperBytes)
        {
            return "The paper must be 10 MB or smaller.";
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return "Only PDF files are accepted.";
        }

        // Every real PDF starts with the bytes "%PDF-".
        var header = new byte[5];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);

        var isPdf = read == 5
            && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44
            && header[3] == 0x46 && header[4] == 0x2D;

        return isPdf ? null : "That file isn't a valid PDF.";
    }

    // Only the access-code index counts as a "code already in use" error.
    // Any other database failure is rethrown instead of being shown as a wrong message.
    private static bool IsAccessCodeViolation(DbUpdateException ex) =>
        ex.InnerException is Microsoft.Data.SqlClient.SqlException sql
        && sql.Number is 2601 or 2627
        && sql.Message.Contains("IX_Exams_AccessCode");

    // Prefers the real UTC instant the browser computed (StartsAtUtc/EndsAtUtc, an ISO
    // string with a trailing Z). Falls back to treating the plain model value as already
    // UTC if JavaScript didn't run (e.g. disabled) — not perfectly correct in that case,
    // but no worse than the behavior before this fix, and keeps the form usable either way.
    private static DateTime ResolveUtc(string? utcIso, DateTime fallbackLocal)
    {
        if (!string.IsNullOrEmpty(utcIso)
            && DateTime.TryParse(utcIso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            return DateTime.SpecifyKind(parsed.ToUniversalTime(), DateTimeKind.Utc);
        }

        return DateTime.SpecifyKind(fallbackLocal, DateTimeKind.Utc);
    }

    // ---- File handling ----

    // The stored name is a fresh GUID. The teacher's file name is never used on disk,
    // which rules out path tricks like "..\..\something".
    private async Task<string> SavePaperAsync(IFormFile file)
    {
        var storedName = Guid.NewGuid().ToString("N") + ".pdf";

        await using var stream = file.OpenReadStream();
        await blobStorage.UploadAsync(PapersContainer, storedName, stream, "application/pdf");

        return storedName;
    }

    private async Task DeletePaperFileAsync(string? storedName)
    {
        if (string.IsNullOrEmpty(storedName))
        {
            return;
        }

        try
        {
            await blobStorage.DeleteAsync(PapersContainer, storedName);
        }
        catch (Exception)
        {
            // A leftover blob is harmless. Failing the whole request over it would be worse.
        }
    }

    // Display name only. Trimmed to fit the 200-character column.
    private static string CleanFileName(string original)
    {
        var name = Path.GetFileNameWithoutExtension(Path.GetFileName(original));
        if (name.Length > 190)
        {
            name = name[..190];
        }
        return name + ".pdf";
    }
}