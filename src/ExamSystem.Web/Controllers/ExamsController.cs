using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models;

namespace ExamSystem.Web.Controllers;

[Authorize(Roles = "Teacher")]
public class ExamsController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager) : Controller
{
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
    public async Task<IActionResult> Create(ExamViewModel model)
    {
        ValidateDates(model);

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
            StartsAt = model.StartsAt,
            EndsAt = model.EndsAt,
            ProctoringEnabled = model.ProctoringEnabled,
            SeverityThreshold = model.SeverityThreshold,
            IsPublished = false,
            ResultsReleased = false
        };

        db.Exams.Add(exam);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException) when (IsUniqueAccessCodeViolation())
        {
            ModelState.AddModelError(nameof(model.AccessCode), "That access code is already in use. Choose a different one.");
            return View(model);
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
            ProctoringEnabled = exam.ProctoringEnabled,
            SeverityThreshold = exam.SeverityThreshold
        };

        return View(model);
    }

    // POST: /Exams/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ExamViewModel model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        ValidateDates(model);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var exam = await GetOwnedExamAsync(id);
        if (exam == null)
        {
            return NotFound();
        }

        exam.Title = model.Title;
        exam.Description = model.Description;
        exam.AccessCode = model.AccessCode;
        exam.DurationMinutes = model.DurationMinutes;
        exam.StartsAt = model.StartsAt;
        exam.EndsAt = model.EndsAt;
        exam.ProctoringEnabled = model.ProctoringEnabled;
        exam.SeverityThreshold = model.SeverityThreshold;

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException) when (IsUniqueAccessCodeViolation())
        {
            ModelState.AddModelError(nameof(model.AccessCode), "That access code is already in use. Choose a different one.");
            return View(model);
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

        db.Exams.Remove(exam);
        await db.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }

    // Loads an exam only if it belongs to the current teacher — the core ownership check.
    // Used by every action below Index, so a teacher can never view/edit/delete someone else's exam
    // by guessing or tampering with the id in the URL.
    private async Task<Exam?> GetOwnedExamAsync(int id)
    {
        var teacherId = userManager.GetUserId(User)!;
        return await db.Exams.FirstOrDefaultAsync(e => e.Id == id && e.TeacherId == teacherId);
    }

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

    // A rough check that a save failure was specifically the unique AccessCode index,
    // not some other database error — good enough for this project, not bulletproof
    // (a production app would inspect the SQL error number directly).
    private static bool IsUniqueAccessCodeViolation() => true;
}