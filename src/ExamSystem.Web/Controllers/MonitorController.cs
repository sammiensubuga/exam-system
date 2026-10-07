using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models;
using ExamSystem.Web.Services;

namespace ExamSystem.Web.Controllers;

[Authorize(Roles = "Teacher")]
public class MonitorController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager,
    IBlobStorageService blobStorage) : Controller
{
    private const string LiveSnapshotsContainer = "live-snapshots";

    // GET: /Monitor/Live/5  (5 is the exam id)
    // The page itself: static shell, no snapshot data embedded. The grid's tiles are
    // filled in and refreshed by the browser calling Feed below, so the page never
    // goes stale even if the teacher leaves it open for the whole exam window.
    public async Task<IActionResult> Live(int id)
    {
        var exam = await GetOwnedExamAsync(id);
        if (exam == null)
        {
            return NotFound();
        }

        if (!exam.ProctoringEnabled)
        {
            TempData["Error"] = "Live monitoring is only available for proctored exams.";
            return RedirectToAction("Index", "Exams");
        }

        ViewData["ExamId"] = exam.Id;
        ViewData["ExamTitle"] = exam.Title;

        return View();
    }

    // GET: /Monitor/Feed/5
    // Polled by the Live page every few seconds. Returns one row per currently
    // in-progress attempt on this exam, with a short-lived URL to that student's
    // latest live frame (if one has been captured yet).
    [HttpGet]
    public async Task<IActionResult> Feed(int id)
    {
        var exam = await GetOwnedExamAsync(id);
        if (exam == null)
        {
            return NotFound();
        }

        var attempts = await db.Attempts
            .Where(a => a.ExamId == id && a.Status == AttemptStatus.InProgress)
            .Include(a => a.Student)
            .ToListAsync();

        var studentIds = attempts.Select(a => a.StudentId).ToList();
        var profiles = await db.StudentProfiles
            .Where(p => studentIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId);

        var rows = new List<object>();

        foreach (var attempt in attempts)
        {
            profiles.TryGetValue(attempt.StudentId, out var profile);

            string? snapshotUrl = null;
            try
            {
                snapshotUrl = await blobStorage.GetDownloadUrlAsync(
                    LiveSnapshotsContainer, $"{attempt.Id}.jpg", TimeSpan.FromMinutes(2));
            }
            catch (FileNotFoundException)
            {
                // No frame captured yet for this attempt — tile shows a placeholder instead.
            }

            var unreadCount = await db.AttemptMessages
                .CountAsync(m => m.AttemptId == attempt.Id && !m.FromTeacher && !m.Read);

            rows.Add(new
            {
                attemptId = attempt.Id,
                studentName = profile?.FullName,
                studentEmail = attempt.Student?.Email ?? "(unknown)",
                severityScore = attempt.SeverityScore,
                severityThreshold = exam.SeverityThreshold,
                snapshotUrl,
                unreadCount
            });
        }

        return Json(new { rows });
    }

    // GET: /Monitor/Messages?attemptId=7&afterId=0
    [HttpGet]
    public async Task<IActionResult> Messages(int attemptId, int afterId = 0)
    {
        var attempt = await db.Attempts
            .Include(a => a.Exam)
            .FirstOrDefaultAsync(a => a.Id == attemptId);

        var teacherId = userManager.GetUserId(User)!;
        if (attempt?.Exam?.TeacherId != teacherId)
        {
            return NotFound();
        }

        var messages = await db.AttemptMessages
            .Where(m => m.AttemptId == attemptId && m.Id > afterId)
            .OrderBy(m => m.SentAt)
            .ToListAsync();

        var unreadFromStudent = messages.Where(m => !m.FromTeacher && !m.Read).ToList();
        if (unreadFromStudent.Count > 0)
        {
            foreach (var m in unreadFromStudent) m.Read = true;
            await db.SaveChangesAsync();
        }

        return Json(messages.Select(m => new
        {
            id = m.Id,
            fromTeacher = m.FromTeacher,
            text = m.Text,
            sentAt = m.SentAt
        }));
    }

    // POST: /Monitor/SendMessage
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendMessage(int attemptId, string text)
    {
        var attempt = await db.Attempts
            .Include(a => a.Exam)
            .FirstOrDefaultAsync(a => a.Id == attemptId);

        var teacherId = userManager.GetUserId(User)!;
        if (attempt?.Exam?.TeacherId != teacherId)
        {
            return NotFound();
        }

        text = (text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 1000)
        {
            return BadRequest();
        }

        db.AttemptMessages.Add(new AttemptMessage
        {
            AttemptId = attemptId,
            FromTeacher = true,
            Text = text,
            SentAt = DateTime.UtcNow,
            Read = false
        });
        await db.SaveChangesAsync();

        return Ok();
    }

    private async Task<Exam?> GetOwnedExamAsync(int id)
    {
        var teacherId = userManager.GetUserId(User)!;
        return await db.Exams.FirstOrDefaultAsync(e => e.Id == id && e.TeacherId == teacherId);
    }
}