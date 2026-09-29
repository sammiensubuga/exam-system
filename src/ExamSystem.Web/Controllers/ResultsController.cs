using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models;

namespace ExamSystem.Web.Controllers;

[Authorize(Roles = "Teacher")]
public class ResultsController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager) : Controller
{
    // GET: /Results?examId=5
    public async Task<IActionResult> Index(int examId)
    {
        var exam = await GetOwnedExamAsync(examId);
        if (exam == null)
        {
            return NotFound();
        }

        var maxPossible = await db.Questions.Where(q => q.ExamId == examId).SumAsync(q => q.Points);

        var attempts = await db.Attempts
            .Where(a => a.ExamId == examId)
            .Include(a => a.Student)
            .Include(a => a.Answers)
            .OrderByDescending(a => a.SubmittedAt ?? a.StartedAt)
            .ToListAsync();

        var rows = attempts.Select(a => new AttemptSummaryViewModel
        {
            AttemptId = a.Id,
            StudentEmail = a.Student?.Email ?? "(unknown)",
            Status = a.Status,
            SubmittedAt = a.SubmittedAt,
            TotalScore = a.TotalScore,
            MaxPossibleScore = maxPossible,
            HasUngradedShortAnswers = a.Answers.Any(ans => !ans.IsGraded)
        }).ToList();

        ViewData["ExamId"] = exam.Id;
        ViewData["ExamTitle"] = exam.Title;

        return View(rows);
    }

    // GET: /Results/Attempt/12  (12 is the attempt id)
    public async Task<IActionResult> Attempt(int id)
    {
        var attempt = await GetOwnedAttemptAsync(id);
        if (attempt == null)
        {
            return NotFound();
        }

        var questions = await db.Questions
            .Where(q => q.ExamId == attempt.ExamId)
            .Include(q => q.Options)
            .OrderBy(q => q.Order)
            .ToListAsync();

        var answersByQuestion = attempt.Answers.ToDictionary(a => a.QuestionId);

        var model = new AttemptDetailViewModel
        {
            AttemptId = attempt.Id,
            ExamId = attempt.ExamId,
            ExamTitle = attempt.Exam!.Title,
            StudentEmail = attempt.Student?.Email ?? "(unknown)",
            Status = attempt.Status,
            StartedAt = attempt.StartedAt,
            SubmittedAt = attempt.SubmittedAt,
            TotalScore = attempt.TotalScore,
            MaxPossibleScore = questions.Sum(q => q.Points),
            Questions = questions.Select(q =>
            {
                answersByQuestion.TryGetValue(q.Id, out var answer);

                return new AttemptQuestionDetail
                {
                    QuestionId = q.Id,
                    Order = q.Order,
                    Type = q.Type,
                    Text = q.Text,
                    Points = q.Points,
                    Options = q.Options.OrderBy(o => o.Order).Select(o => new AttemptOptionDetail
                    {
                        OptionId = o.Id,
                        Text = o.Text,
                        IsCorrect = o.IsCorrect,
                        WasSelected = answer?.SelectedOptionId == o.Id
                    }).ToList(),
                    TextAnswer = answer?.TextAnswer,
                    PointsAwarded = answer?.PointsAwarded,
                    IsGraded = answer?.IsGraded ?? false
                };
            }).ToList()
        };

        return View(model);
    }

    // POST: /Results/GradeShortAnswer
    // The only place in the app a teacher can set points on a short-answer question.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GradeShortAnswer(int attemptId, int questionId, int points)
    {
        var attempt = await GetOwnedAttemptAsync(attemptId);
        if (attempt == null)
        {
            return NotFound();
        }

        var question = await db.Questions.FirstOrDefaultAsync(q => q.Id == questionId && q.ExamId == attempt.ExamId);
        if (question == null || question.Type != QuestionType.ShortAnswer)
        {
            return BadRequest("That question is not a short answer question on this exam.");
        }

        if (points < 0 || points > question.Points)
        {
            ModelState.AddModelError(string.Empty, $"Points must be between 0 and {question.Points}.");
            return RedirectToAction(nameof(Attempt), new { id = attemptId });
        }

        var answer = attempt.Answers.FirstOrDefault(a => a.QuestionId == questionId);
        if (answer == null)
        {
            answer = new Answer { AttemptId = attemptId, QuestionId = questionId, SavedAt = DateTime.Now };
            db.Answers.Add(answer);
        }

        answer.PointsAwarded = points;
        answer.IsGraded = true;

        // Recompute the whole attempt's total from every graded answer, rather than
        // adding this question's delta on top of the old total. That way the total
        // can never drift out of sync with what is actually stored per question.
        var allAnswers = attempt.Id == answer.AttemptId
            ? attempt.Answers.Where(a => a.QuestionId != questionId).Append(answer)
            : attempt.Answers;

        attempt.TotalScore = allAnswers.Where(a => a.IsGraded).Sum(a => a.PointsAwarded ?? 0);

        await db.SaveChangesAsync();

        return RedirectToAction(nameof(Attempt), new { id = attemptId });
    }

    // ---- Ownership ----

    private async Task<Exam?> GetOwnedExamAsync(int examId)
    {
        var teacherId = userManager.GetUserId(User)!;
        return await db.Exams.FirstOrDefaultAsync(e => e.Id == examId && e.TeacherId == teacherId);
    }

    // An attempt belongs to this screen only if its exam belongs to this teacher.
    // A teacher can never open another teacher's students' results by guessing an id.
    private async Task<Attempt?> GetOwnedAttemptAsync(int id)
    {
        var teacherId = userManager.GetUserId(User)!;
        return await db.Attempts
            .Include(a => a.Exam)
            .Include(a => a.Student)
            .Include(a => a.Answers)
            .FirstOrDefaultAsync(a => a.Id == id && a.Exam!.TeacherId == teacherId);
    }
}