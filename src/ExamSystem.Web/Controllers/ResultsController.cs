using System.Text;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models;
using ExamSystem.Web.Services;

namespace ExamSystem.Web.Controllers;

[Authorize(Roles = "Teacher")]
public class ResultsController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager,
    IBlobStorageService blobStorage) : Controller
{
    private const string SnapshotsContainer = "snapshots";

    // GET: /Results?examId=5
    public async Task<IActionResult> Index(int examId)
    {
        var exam = await GetOwnedExamAsync(examId);
        if (exam == null)
        {
            return NotFound();
        }

        var rows = await BuildSummaryRowsAsync(exam);

        ViewData["ExamId"] = exam.Id;
        ViewData["ExamTitle"] = exam.Title;
        ViewData["ResultsReleased"] = exam.ResultsReleased;

        return View(rows);
    }

    // GET: /Results/ExportCsv?examId=5
    // A plain, spreadsheet-ready report: one row per attempt, same data as the Index
    // table. No photos or per-question detail — this is the "give me a list" report,
    // not a replacement for reviewing an individual attempt.
    public async Task<IActionResult> ExportCsv(int examId)
    {
        var exam = await GetOwnedExamAsync(examId);
        if (exam == null)
        {
            return NotFound();
        }

        var rows = await BuildSummaryRowsAsync(exam);

        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", new[]
        {
            "Student Name", "Email", "Registration Number", "Status", "Submitted At", "Score", "Max Score"
        }.Select(CsvEscape)));

        foreach (var row in rows)
        {
            csv.AppendLine(string.Join(",", new[]
            {
                row.StudentName ?? "",
                row.StudentEmail,
                row.RegistrationNumber ?? "",
                row.Status.ToString(),
                row.SubmittedAt?.ToString("yyyy-MM-dd HH:mm") ?? "",
                row.TotalScore.ToString(),
                row.MaxPossibleScore.ToString()
            }.Select(CsvEscape)));
        }

        var bytes = Encoding.UTF8.GetBytes(csv.ToString());
        var fileName = $"{SanitizeFileName(exam.Title)}-results.csv";

        return File(bytes, "text/csv", fileName);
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

        var proctorEvents = await db.ProctorEvents
      .Where(e => e.AttemptId == attempt.Id)
      .OrderBy(e => e.OccurredAt)
      .ToListAsync();

        var studentProfile = await db.StudentProfiles.FirstOrDefaultAsync(p => p.UserId == attempt.StudentId);

        var model = new AttemptDetailViewModel
        {
            AttemptId = attempt.Id,
            ExamId = attempt.ExamId,
            ExamTitle = attempt.Exam!.Title,
            StudentEmail = attempt.Student?.Email ?? "(unknown)",
            StudentName = studentProfile?.FullName,
            RegistrationNumber = studentProfile?.RegistrationNumber,
            Status = attempt.Status,
            StartedAt = attempt.StartedAt,
            SubmittedAt = attempt.SubmittedAt,
            TotalScore = attempt.TotalScore,
            MaxPossibleScore = questions.Sum(q => q.Points),
            SeverityScore = attempt.SeverityScore,
            ReviewNote = attempt.ReviewNote,
            ProctorEvents = proctorEvents.Select(e => new ProctorEventDetail
            {
                Type = e.Type,
                OccurredAt = e.OccurredAt,
                SeverityPoints = e.SeverityPoints,
                SnapshotId = e.SnapshotPath != null ? e.Id.ToString() : null
            }).ToList(),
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
            answer = new Answer { AttemptId = attemptId, QuestionId = questionId, SavedAt = DateTime.UtcNow };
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

        TempData["Success"] = $"Grade saved for Q{question.Order}: {points} / {question.Points} pts.";
        return RedirectToAction(nameof(Attempt), new { id = attemptId });
    }

    // POST: /Results/ReleaseResults
    // Flips the one flag that unlocks the student-facing Result page for every attempt
    // on this exam. Nothing else changes: grading, scores, and the proctoring log are
    // all exactly as they were — this just decides whether a student can see them yet.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReleaseResults(int examId)
    {
        var exam = await GetOwnedExamAsync(examId);
        if (exam == null)
        {
            return NotFound();
        }

        exam.ResultsReleased = true;
        await db.SaveChangesAsync();

        TempData["Success"] = "Results released — students can now see their scores.";
        return RedirectToAction(nameof(Index), new { examId });
    }

    // POST: /Results/UnreleaseResults
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UnreleaseResults(int examId)
    {
        var exam = await GetOwnedExamAsync(examId);
        if (exam == null)
        {
            return NotFound();
        }

        exam.ResultsReleased = false;
        await db.SaveChangesAsync();

        TempData["Success"] = "Results hidden from students again.";
        return RedirectToAction(nameof(Index), new { examId });
    }

    // GET: /Results/Snapshot/44  (44 is the ProctorEvent id, not the attempt id or a filename)
    // Ownership runs through TWO steps here: this event's attempt, then that attempt's
    // exam, then that exam's teacher. Guessing an id at any point in that chain fails closed.
    public async Task<IActionResult> Snapshot(int id)
    {
        var evt = await db.ProctorEvents
            .Include(e => e.Attempt)
            .ThenInclude(a => a!.Exam)
            .FirstOrDefaultAsync(e => e.Id == id);

        var teacherId = userManager.GetUserId(User)!;
        if (evt?.SnapshotPath == null || evt.Attempt?.Exam?.TeacherId != teacherId)
        {
            return NotFound();
        }

        try
        {
            var url = await blobStorage.GetDownloadUrlAsync(SnapshotsContainer, evt.SnapshotPath, TimeSpan.FromMinutes(5));
            return Redirect(url);
        }
        catch (FileNotFoundException)
        {
            return NotFound();
        }
    }

    // ---- Ownership ----

    // POST: /Results/ReverseTermination
    // The one place a ProctorTerminated attempt can be brought back. Per the project's
    // rule that an auto-submit must be reversible: this only changes a status and appends
    // a note, it never deletes the ProctorEvent log or the snapshots behind it.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReverseTermination(int attemptId, string reviewNote)
    {
        var attempt = await GetOwnedAttemptAsync(attemptId);
        if (attempt == null)
        {
            return NotFound();
        }

        if (attempt.Status != AttemptStatus.ProctorTerminated)
        {
            return BadRequest("This attempt was not proctor-terminated.");
        }

        if (string.IsNullOrWhiteSpace(reviewNote))
        {
            ModelState.AddModelError(string.Empty, "A short note is required when reversing a termination.");
            return RedirectToAction(nameof(Attempt), new { id = attemptId });
        }

        // Treated as a normal submission from here: whatever was answered and graded
        // before the termination stands. The proctoring log itself is untouched.
        attempt.Status = AttemptStatus.Submitted;
        attempt.ReviewNote = reviewNote.Trim();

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

    // Shared by Index and ExportCsv, so the on-screen table and the downloaded file
    // always agree with each other — same query, same shape, just rendered differently.
    private async Task<List<AttemptSummaryViewModel>> BuildSummaryRowsAsync(Exam exam)
    {
        var maxPossible = await db.Questions.Where(q => q.ExamId == exam.Id).SumAsync(q => q.Points);

        var attempts = await db.Attempts
            .Where(a => a.ExamId == exam.Id)
            .Include(a => a.Student)
            .Include(a => a.Answers)
            .OrderByDescending(a => a.SubmittedAt ?? a.StartedAt)
            .ToListAsync();

        var studentIds = attempts.Select(a => a.StudentId).Distinct().ToList();
        var profiles = await db.StudentProfiles
            .Where(p => studentIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId);

        return attempts.Select(a =>
        {
            profiles.TryGetValue(a.StudentId, out var profile);

            return new AttemptSummaryViewModel
            {
                AttemptId = a.Id,
                StudentEmail = a.Student?.Email ?? "(unknown)",
                StudentName = profile?.FullName,
                RegistrationNumber = profile?.RegistrationNumber,
                Status = a.Status,
                SubmittedAt = a.SubmittedAt,
                TotalScore = a.TotalScore,
                MaxPossibleScore = maxPossible,
                HasUngradedShortAnswers = a.Answers.Any(ans => !ans.IsGraded)
            };
        }).ToList();
    }

    // Wraps a CSV field in quotes and escapes any embedded quotes, only when needed —
    // keeps the common case (plain names, no commas) readable in the raw file.
    private static string CsvEscape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        return value;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Where(c => !invalid.Contains(c)).ToArray()).Trim();
        return string.IsNullOrEmpty(cleaned) ? "exam" : cleaned;
    }
}