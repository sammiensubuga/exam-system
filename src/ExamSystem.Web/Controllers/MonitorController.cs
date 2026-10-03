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

            rows.Add(new
            {
                attemptId = attempt.Id,
                studentName = profile?.FullName,
                studentEmail = attempt.Student?.Email ?? "(unknown)",
                severityScore = attempt.SeverityScore,
                severityThreshold = exam.SeverityThreshold,
                snapshotUrl
            });
        }

        return Json(new { rows });
    }

    private async Task<Exam?> GetOwnedExamAsync(int id)
    {
        var teacherId = userManager.GetUserId(User)!;
        return await db.Exams.FirstOrDefaultAsync(e => e.Id == id && e.TeacherId == teacherId);
    }
}