using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models;

namespace ExamSystem.Web.Controllers;

[Authorize(Roles = "Student")]
public class AttemptsController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager) : Controller
{
    // GET: /Attempts/Enter
    public IActionResult Enter()
    {
        return View(new EnterCodeViewModel());
    }

    // POST: /Attempts/Enter
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Enter(EnterCodeViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var lookup = await LookupAsync(model.Code);

        if (lookup.ExistingAttempt != null)
        {
            return RedirectToAction(nameof(Take), new { id = lookup.ExistingAttempt.Id });
        }

        if (lookup.Problem != null)
        {
            ModelState.AddModelError(nameof(model.Code), lookup.Problem);
            return View(model);
        }

        // Redirect instead of returning the view, so refreshing the next page never re-posts the code.
        return RedirectToAction(nameof(Ready), new { code = lookup.Exam!.AccessCode });
    }

    // GET: /Attempts/Ready?code=PROG101
    // Shows what the exam is. Nothing is started and no timer runs on this page.
    public async Task<IActionResult> Ready(string? code)
    {
        var lookup = await LookupAsync(code ?? "");

        if (lookup.ExistingAttempt != null)
        {
            return RedirectToAction(nameof(Take), new { id = lookup.ExistingAttempt.Id });
        }

        if (lookup.Problem != null)
        {
            TempData["Error"] = lookup.Problem;
            return RedirectToAction(nameof(Enter));
        }

        var exam = lookup.Exam!;

        var model = new ExamIntroViewModel
        {
            Title = exam.Title,
            Description = exam.Description,
            DurationMinutes = exam.DurationMinutes,
            QuestionCount = await db.Questions.CountAsync(q => q.ExamId == exam.Id),
            TotalPoints = await db.Questions.Where(q => q.ExamId == exam.Id).SumAsync(q => q.Points),
            HasPaper = exam.PaperPath != null,
            ProctoringEnabled = exam.ProctoringEnabled,
            Code = exam.AccessCode
        };

        return View(model);
    }

    // POST: /Attempts/Start
    // This is the only place an Attempt is created, and therefore the only place the clock starts.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(string? code)
    {
        // Everything is checked again here. The Ready page proves nothing, because anyone can post
        // to this action directly.
        var lookup = await LookupAsync(code ?? "");

        if (lookup.ExistingAttempt != null)
        {
            return RedirectToAction(nameof(Take), new { id = lookup.ExistingAttempt.Id });
        }

        if (lookup.Problem != null)
        {
            TempData["Error"] = lookup.Problem;
            return RedirectToAction(nameof(Enter));
        }

        var exam = lookup.Exam!;
        var studentId = userManager.GetUserId(User)!;

        // The server decides both timestamps. The browser sends neither.
        var now = DateTime.Now;
        var attempt = new Attempt
        {
            ExamId = exam.Id,
            StudentId = studentId,
            StartedAt = now,
            DeadlineAt = now.AddMinutes(exam.DurationMinutes),
            Status = AttemptStatus.InProgress
        };

        db.Attempts.Add(attempt);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsDuplicateAttempt(ex))
        {
            // A double-click or a second tab won the race. Resume theirs instead of failing.
            db.ChangeTracker.Clear();
            var existing = await db.Attempts.FirstAsync(a => a.ExamId == exam.Id && a.StudentId == studentId);
            return RedirectToAction(nameof(Take), new { id = existing.Id });
        }

        return RedirectToAction(nameof(Take), new { id = attempt.Id });
    }

    // GET: /Attempts/Take/7
    // Placeholder. Steps 6 and 7 replace this with the real exam page.
    public async Task<IActionResult> Take(int id)
    {
        var studentId = userManager.GetUserId(User)!;

        // A student can only ever load their own attempt. Any other id is a 404.
        var attempt = await db.Attempts
            .Include(a => a.Exam)
            .FirstOrDefaultAsync(a => a.Id == id && a.StudentId == studentId);

        if (attempt == null)
        {
            return NotFound();
        }

        // The entity is not passed to the view. It carries TotalScore and ReviewNote,
        // and a student's browser should only ever get what the page actually shows.
        ViewData["ExamTitle"] = attempt.Exam!.Title;
        ViewData["StartedAt"] = attempt.StartedAt;
        ViewData["DeadlineAt"] = attempt.DeadlineAt;
        ViewData["Status"] = attempt.Status.ToString();
        ViewData["SecondsLeft"] = attempt.Status == AttemptStatus.InProgress
            ? Math.Max(0, (int)(attempt.DeadlineAt - DateTime.Now).TotalSeconds)
            : 0;

        return View();
    }

    // ---- Lookup and rules ----

    private sealed record Lookup(Exam? Exam, Attempt? ExistingAttempt, string? Problem);

    private async Task<Lookup> LookupAsync(string code)
    {
        code = code.Trim();

        // A draft exam gets the same answer as a code that doesn't exist,
        // so students can't discover unpublished exams by guessing.
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.AccessCode == code && e.IsPublished);
        if (exam == null)
        {
            return new Lookup(null, null, "No exam found for that code. Check it and try again.");
        }

        // A student who already started can always get back to their attempt.
        // Their deadline governs it from here, not the exam's end time.
        var studentId = userManager.GetUserId(User)!;
        var existing = await db.Attempts.FirstOrDefaultAsync(a => a.ExamId == exam.Id && a.StudentId == studentId);
        if (existing != null)
        {
            return new Lookup(exam, existing, null);
        }

        var now = DateTime.Now;

        if (now < exam.StartsAt)
        {
            return new Lookup(exam, null, $"This exam opens on {exam.StartsAt:MMM d, yyyy h:mm tt}.");
        }

        if (now > exam.EndsAt)
        {
            return new Lookup(exam, null, "This exam has closed.");
        }

        return new Lookup(exam, null, null);
    }

    private static bool IsDuplicateAttempt(DbUpdateException ex) =>
        ex.InnerException is Microsoft.Data.SqlClient.SqlException sql
        && sql.Number is 2601 or 2627
        && sql.Message.Contains("IX_Attempts_ExamId_StudentId");
}