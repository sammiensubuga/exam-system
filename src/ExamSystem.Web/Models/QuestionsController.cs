using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models;

namespace ExamSystem.Web.Controllers;

[Authorize(Roles = "Teacher")]
public class QuestionsController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager) : Controller
{
    // GET: /Questions?examId=5
    public async Task<IActionResult> Index(int examId)
    {
        var exam = await GetOwnedExamAsync(examId);
        if (exam == null)
        {
            return NotFound();
        }

        var questions = await db.Questions
            .Where(q => q.ExamId == examId)
            .Include(q => q.Options)
            .OrderBy(q => q.Order)
            .ToListAsync();

        ViewData["ExamId"] = exam.Id;
        ViewData["ExamTitle"] = exam.Title;
        ViewData["Locked"] = await IsLockedAsync(exam.Id);

        return View(questions);
    }

    // GET: /Questions/Create?examId=5
    public async Task<IActionResult> Create(int examId)
    {
        var exam = await GetOwnedExamAsync(examId);
        if (exam == null)
        {
            return NotFound();
        }

        if (await IsLockedAsync(examId))
        {
            return LockedRedirect(examId);
        }

        var lastOrder = await db.Questions
            .Where(q => q.ExamId == examId)
            .MaxAsync(q => (int?)q.Order) ?? 0;

        ViewData["ExamTitle"] = exam.Title;
        return View("Form", new QuestionViewModel { ExamId = examId, Order = lastOrder + 1 });
    }

    // POST: /Questions/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(QuestionViewModel model)
    {
        // ExamId arrives from a hidden field, so it is only ever used to look up an exam
        // this teacher owns. A tampered value simply gets a 404.
        var exam = await GetOwnedExamAsync(model.ExamId);
        if (exam == null)
        {
            return NotFound();
        }

        if (await IsLockedAsync(exam.Id))
        {
            return LockedRedirect(exam.Id);
        }

        ValidateQuestion(model);

        if (!ModelState.IsValid)
        {
            ViewData["ExamTitle"] = exam.Title;
            return View("Form", model);
        }

        var question = new Question
        {
            ExamId = exam.Id,
            Type = model.Type,
            Text = model.Text.Trim(),
            Points = model.Points,
            Order = model.Order,
            Options = BuildOptions(model)
        };

        db.Questions.Add(question);
        await db.SaveChangesAsync();

        return RedirectToAction(nameof(Index), new { examId = exam.Id });
    }

    // GET: /Questions/Edit/12
    public async Task<IActionResult> Edit(int id)
    {
        var question = await GetOwnedQuestionAsync(id);
        if (question == null)
        {
            return NotFound();
        }

        if (await IsLockedAsync(question.ExamId))
        {
            return LockedRedirect(question.ExamId);
        }

        ViewData["ExamTitle"] = question.Exam!.Title;
        return View("Form", ToViewModel(question));
    }

    // POST: /Questions/Edit/12
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, QuestionViewModel model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        var question = await GetOwnedQuestionAsync(id);
        if (question == null)
        {
            return NotFound();
        }

        if (await IsLockedAsync(question.ExamId))
        {
            return LockedRedirect(question.ExamId);
        }

        model.ExamId = question.ExamId;
        ValidateQuestion(model);

        if (!ModelState.IsValid)
        {
            ViewData["ExamTitle"] = question.Exam!.Title;
            return View("Form", model);
        }

        question.Type = model.Type;
        question.Text = model.Text.Trim();
        question.Points = model.Points;
        question.Order = model.Order;

        // No attempts exist (checked above), so nothing references these options yet.
        // Replacing them wholesale is safe and much simpler than diffing.
        db.Options.RemoveRange(question.Options.ToList());
        foreach (var option in BuildOptions(model))
        {
            option.QuestionId = question.Id;
            db.Options.Add(option);
        }

        await db.SaveChangesAsync();

        return RedirectToAction(nameof(Index), new { examId = question.ExamId });
    }

    // POST: /Questions/Delete/12
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var question = await GetOwnedQuestionAsync(id);
        if (question == null)
        {
            return NotFound();
        }

        var examId = question.ExamId;

        if (await IsLockedAsync(examId))
        {
            return LockedRedirect(examId);
        }

        db.Questions.Remove(question); // its options cascade-delete
        await db.SaveChangesAsync();

        return RedirectToAction(nameof(Index), new { examId });
    }

    // POST: /Questions/GenerateAnswerSheet
    // Bulk-creates a run of plain ShortAnswer slots, matching a standard paper's
    // numbering, instead of a teacher building each one by hand through the form.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateAnswerSheet(GenerateAnswerSheetViewModel model)
    {
        var exam = await GetOwnedExamAsync(model.ExamId);
        if (exam == null)
        {
            return NotFound();
        }

        if (await IsLockedAsync(exam.Id))
        {
            return LockedRedirect(exam.Id);
        }

        var newQuestions = new List<Question>();
        for (var i = 0; i < model.Count; i++)
        {
            var number = model.StartAt + i;
            newQuestions.Add(new Question
            {
                ExamId = exam.Id,
                Type = QuestionType.ShortAnswer,
                // A clear placeholder the teacher can edit to the real wording later,
                // but which already tells a student exactly which paper number this is.
                Text = $"Answer for question {number} on the paper.",
                Points = model.PointsEach,
                Order = number
            });
        }

        db.Questions.AddRange(newQuestions);
        await db.SaveChangesAsync();

        TempData["Success"] = $"Added {model.Count} answer slots, numbered {model.StartAt} to {model.StartAt + model.Count - 1}.";
        return RedirectToAction(nameof(Index), new { examId = exam.Id });
    }

    // ---- Ownership: the security boundary for this whole controller ----

    // ---- Ownership: the security boundary for this whole controller ----

    private async Task<Exam?> GetOwnedExamAsync(int examId)
    {
        var teacherId = userManager.GetUserId(User)!;
        return await db.Exams.FirstOrDefaultAsync(e => e.Id == examId && e.TeacherId == teacherId);
    }

    // Ownership is checked through the parent exam, so a teacher can't reach
    // someone else's question by guessing its id.
    private async Task<Question?> GetOwnedQuestionAsync(int id)
    {
        var teacherId = userManager.GetUserId(User)!;
        return await db.Questions
            .Include(q => q.Options)
            .Include(q => q.Exam)
            .FirstOrDefaultAsync(q => q.Id == id && q.Exam!.TeacherId == teacherId);
    }

    // Once any student has started, editing questions would change an exam mid-flight,
    // and the database refuses to delete questions that have answers anyway.
    private Task<bool> IsLockedAsync(int examId) =>
        db.Attempts.AnyAsync(a => a.ExamId == examId);

    private IActionResult LockedRedirect(int examId)
    {
        TempData["Error"] = "This exam already has student attempts, so its questions can no longer be changed.";
        return RedirectToAction(nameof(Index), new { examId });
    }

    // ---- Validation and mapping ----

    private void ValidateQuestion(QuestionViewModel model)
    {
        if (model.Type != QuestionType.MultipleChoice)
        {
            return;
        }

        if (model.OptionTexts.Count > 4)
        {
            ModelState.AddModelError(nameof(model.OptionTexts), "A question can have at most four options.");
            return;
        }

        if (model.OptionTexts.Any(t => t != null && t.Length > 1000))
        {
            ModelState.AddModelError(nameof(model.OptionTexts), "Each option must be 1000 characters or fewer.");
            return;
        }

        var filled = model.OptionTexts
            .Select((text, index) => (Text: text?.Trim(), Index: index))
            .Where(x => !string.IsNullOrWhiteSpace(x.Text))
            .ToList();

        if (filled.Count < 2)
        {
            ModelState.AddModelError(nameof(model.OptionTexts), "Enter at least two options.");
        }
        else if (!filled.Any(x => x.Index == model.CorrectIndex))
        {
            ModelState.AddModelError(nameof(model.CorrectIndex), "Mark one of the filled-in options as the correct answer.");
        }
    }

    // Options are always built here on the server. The browser only sends option text
    // and which one is correct, and never gets to create Option rows itself.
    private static List<Option> BuildOptions(QuestionViewModel model)
    {
        switch (model.Type)
        {
            case QuestionType.MultipleChoice:
                {
                    var options = new List<Option>();
                    var order = 1;
                    for (var i = 0; i < model.OptionTexts.Count; i++)
                    {
                        var text = model.OptionTexts[i]?.Trim();
                        if (string.IsNullOrWhiteSpace(text))
                        {
                            continue;
                        }

                        options.Add(new Option
                        {
                            Text = text,
                            IsCorrect = i == model.CorrectIndex,
                            Order = order++
                        });
                    }
                    return options;
                }

            case QuestionType.TrueFalse:
                return new List<Option>
                {
                    new() { Text = "True", IsCorrect = model.TrueFalseAnswer, Order = 1 },
                    new() { Text = "False", IsCorrect = !model.TrueFalseAnswer, Order = 2 }
                };

            default: // ShortAnswer has no options
                return new List<Option>();
        }
    }

    private static QuestionViewModel ToViewModel(Question question)
    {
        var model = new QuestionViewModel
        {
            Id = question.Id,
            ExamId = question.ExamId,
            Type = question.Type,
            Text = question.Text,
            Points = question.Points,
            Order = question.Order
        };

        var ordered = question.Options.OrderBy(o => o.Order).ToList();

        if (question.Type == QuestionType.MultipleChoice)
        {
            model.OptionTexts = ordered.Select(o => (string?)o.Text).ToList();
            while (model.OptionTexts.Count < 4)
            {
                model.OptionTexts.Add("");
            }

            var correct = ordered.FindIndex(o => o.IsCorrect);
            model.CorrectIndex = correct < 0 ? 0 : correct;
        }
        else if (question.Type == QuestionType.TrueFalse)
        {
            model.TrueFalseAnswer = ordered.FirstOrDefault()?.IsCorrect ?? true;
        }

        return model;
    }
}