using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models;
using ExamSystem.Web.Services;

namespace ExamSystem.Web.Controllers;

[Authorize(Roles = "Student")]
public class AttemptsController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager,
    IBlobStorageService blobStorage) : Controller
{
    private const string PapersContainer = "papers";
    private const string SnapshotsContainer = "snapshots";
    private const string LiveSnapshotsContainer = "live-snapshots";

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

        return RedirectToAction(nameof(Ready), new { code = lookup.Exam!.AccessCode });
    }

    // GET: /Attempts/Ready?code=PROG101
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

    // GET: /Attempts/Consent?code=PROG101
    // Shown only for a proctored exam, after Ready and before Start. The camera itself
    // does not turn on until the student reaches the Take page having agreed here.
    public async Task<IActionResult> Consent(string? code)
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

        // A student who edits the URL to reach Consent on a non-proctored exam
        // is simply sent on to where they belong instead.
        if (!exam.ProctoringEnabled)
        {
            return RedirectToAction(nameof(Ready), new { code = exam.AccessCode });
        }

        return View(new ProctorConsentViewModel { ExamTitle = exam.Title, Code = exam.AccessCode });
    }

    // POST: /Attempts/Start
    // The only place an Attempt is created, so the only place the clock starts.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(string? code)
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
        var studentId = userManager.GetUserId(User)!;

        // UTC from here on: the server's clock (Azure App Service, Linux) runs in UTC,
        // and the browser is told the deadline is UTC too (see Take.cshtml). Keeping both
        // sides on the same clock is what AttemptClock's relative math depends on.
        var now = DateTime.UtcNow;
        var attempt = new Attempt
        {
            ExamId = exam.Id,
            StudentId = studentId,
            StartedAt = now,
            DeadlineAt = AttemptClock.ComputeDeadline(now, exam.DurationMinutes),
            Status = AttemptStatus.InProgress
        };

        db.Attempts.Add(attempt);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsDuplicateAttempt(ex))
        {
            db.ChangeTracker.Clear();
            var existing = await db.Attempts.FirstAsync(a => a.ExamId == exam.Id && a.StudentId == studentId);
            return RedirectToAction(nameof(Take), new { id = existing.Id });
        }

        return RedirectToAction(nameof(Take), new { id = attempt.Id });
    }

    // GET: /Attempts/Results
    // Every attempt this student has, with a score shown only where the teacher
    // has actually released results for that exam — same rule the Result detail
    // page and the dashboard both already enforce.
    public async Task<IActionResult> Results()
    {
        var studentId = userManager.GetUserId(User)!;

        var attempts = await db.Attempts
            .Where(a => a.StudentId == studentId)
            .Include(a => a.Exam)
            .OrderByDescending(a => a.SubmittedAt ?? a.StartedAt)
            .ToListAsync();

        var examIds = attempts.Select(a => a.ExamId).Distinct().ToList();
        var maxByExam = await db.Questions
            .Where(q => examIds.Contains(q.ExamId))
            .GroupBy(q => q.ExamId)
            .Select(g => new { ExamId = g.Key, Max = g.Sum(q => q.Points) })
            .ToDictionaryAsync(x => x.ExamId, x => x.Max);

        var rows = attempts.Select(a =>
        {
            maxByExam.TryGetValue(a.ExamId, out var max);

            return new StudentAttemptRow
            {
                AttemptId = a.Id,
                ExamTitle = a.Exam!.Title,
                Status = a.Status.ToString(),
                SubmittedAt = a.SubmittedAt,
                Score = (a.Status != AttemptStatus.InProgress && a.Exam.ResultsReleased) ? a.TotalScore : null,
                MaxScore = max
            };
        }).ToList();

        return View(rows);
    }


    // GET: /Attempts/Take/7
    public async Task<IActionResult> Take(int id)
    {
        var attempt = await GetOwnAttemptAsync(id, includeExam: true);
        if (attempt == null)
        {
            return NotFound();
        }

        // Loading the page counts as touching the attempt, so an overdue one is closed right here.
        var now = DateTime.UtcNow;
        await CloseIfOverdueAsync(attempt, now);

        var questions = await db.Questions
            .Where(q => q.ExamId == attempt.ExamId)
            .Include(q => q.Options)
            .OrderBy(q => q.Order)
            .ToListAsync();

        // One query for every saved answer, instead of one query per question.
        var savedAnswers = await db.Answers
            .Where(a => a.AttemptId == attempt.Id)
            .ToDictionaryAsync(a => a.QuestionId);

        var questionViewModels = new List<TakeQuestionViewModel>();

        foreach (var q in questions)
        {
            savedAnswers.TryGetValue(q.Id, out var savedAnswer);

            var optionViewModels = new List<TakeOptionViewModel>();
            foreach (var o in q.Options.OrderBy(o => o.Order))
            {
                // Only Id and Text cross into this list. IsCorrect stops here.
                optionViewModels.Add(new TakeOptionViewModel { OptionId = o.Id, Text = o.Text });
            }

            questionViewModels.Add(new TakeQuestionViewModel
            {
                QuestionId = q.Id,
                Order = q.Order,
                Type = q.Type,
                Text = q.Text,
                Points = q.Points,
                Options = optionViewModels,
                SelectedOptionId = savedAnswer?.SelectedOptionId,
                TextAnswer = savedAnswer?.TextAnswer
            });
        }

        var model = new TakeExamViewModel
        {
            AttemptId = attempt.Id,
            ExamTitle = attempt.Exam!.Title,
            ExamDescription = attempt.Exam.Description,
            HasPaper = attempt.Exam.PaperPath != null,
            ProctoringEnabled = attempt.Exam.ProctoringEnabled,
            DeadlineAt = attempt.DeadlineAt,
            Status = attempt.Status.ToString(),
            SecondsLeft = attempt.Status == AttemptStatus.InProgress
                ? AttemptClock.SecondsRemaining(attempt.DeadlineAt, now)
                : 0,
            Questions = questionViewModels
        };

        return View(model);
    }

    // GET: /Attempts/Paper/7  (7 is the attempt id, not the exam id)
    // GET: /Attempts/Result/7  (7 is the attempt id)
    // Read-only, released-results view for the student themself. Nothing here is shown
    // unless the attempt has actually ended AND the teacher has flipped ResultsReleased —
    // the same rule the server has enforced from the start, just finally surfaced to a
    // UI a student can reach.
    public async Task<IActionResult> Result(int id)
    {
        var attempt = await GetOwnAttemptAsync(id, includeExam: true);
        if (attempt == null)
        {
            return NotFound();
        }

        if (attempt.Status == AttemptStatus.InProgress)
        {
            return RedirectToAction(nameof(Take), new { id });
        }

        if (!attempt.Exam!.ResultsReleased)
        {
            TempData["Error"] = "Results for this exam haven't been released yet.";
            return RedirectToAction("Index", "Home");
        }

        var questions = await db.Questions
            .Where(q => q.ExamId == attempt.ExamId)
            .Include(q => q.Options)
            .OrderBy(q => q.Order)
            .ToListAsync();

        var answers = await db.Answers
            .Where(a => a.AttemptId == attempt.Id)
            .ToDictionaryAsync(a => a.QuestionId);

        var model = new StudentAttemptResultViewModel
        {
            AttemptId = attempt.Id,
            ExamTitle = attempt.Exam.Title,
            Status = attempt.Status.ToString(),
            SubmittedAt = attempt.SubmittedAt,
            TotalScore = attempt.TotalScore,
            MaxPossibleScore = questions.Sum(q => q.Points),
            Questions = questions.Select(q =>
            {
                answers.TryGetValue(q.Id, out var answer);

                return new StudentResultQuestion
                {
                    Order = q.Order,
                    Type = q.Type,
                    Text = q.Text,
                    Points = q.Points,
                    PointsAwarded = answer?.PointsAwarded,
                    IsGraded = answer?.IsGraded ?? false,
                    TextAnswer = answer?.TextAnswer,
                    Options = q.Options.OrderBy(o => o.Order).Select(o => new StudentResultOption
                    {
                        Text = o.Text,
                        IsCorrect = o.IsCorrect,
                        WasSelected = answer?.SelectedOptionId == o.Id
                    }).ToList()
                };
            }).ToList()
        };

        return View(model);
    }

    // Only served to a student who has an attempt on this exact exam. Never before Start,
    // and never for an exam that isn't theirs.
    public async Task<IActionResult> Paper(int id)
    {
        var attempt = await GetOwnAttemptAsync(id, includeExam: true);
        if (attempt?.Exam?.PaperPath == null)
        {
            return NotFound();
        }

        try
        {
            var url = await blobStorage.GetDownloadUrlAsync(PapersContainer, attempt.Exam.PaperPath, TimeSpan.FromMinutes(5));
            return Redirect(url);
        }
        catch (FileNotFoundException)
        {
            return NotFound();
        }
    }

    // POST: /Attempts/Save
    // Stores ONE answer. The browser sends what the student chose. The server decides whether
    // it is accepted. Nothing here is graded, and the response never says whether an answer was right.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int attemptId, int questionId, int? selectedOptionId, string? textAnswer)
    {
        var attempt = await GetOwnAttemptAsync(attemptId);
        if (attempt == null)
        {
            return NotFound();
        }

        var now = DateTime.UtcNow;
        await CloseIfOverdueAsync(attempt, now);

        if (attempt.Status != AttemptStatus.InProgress)
        {
            return Conflict(new
            {
                saved = false,
                status = attempt.Status.ToString(),
                message = "This attempt has ended, so the answer was not saved."
            });
        }

        // The question must belong to THIS attempt's exam. A tampered questionId from another exam is rejected.
        var question = await db.Questions
            .Include(q => q.Options)
            .FirstOrDefaultAsync(q => q.Id == questionId && q.ExamId == attempt.ExamId);

        if (question == null)
        {
            return BadRequest(new { saved = false, message = "That question is not part of this exam." });
        }

        int? optionId = null;
        string? text = null;

        if (question.Type == QuestionType.ShortAnswer)
        {
            if (selectedOptionId != null)
            {
                return BadRequest(new { saved = false, message = "This question takes a typed answer." });
            }

            text = textAnswer?.Trim();
            if (text != null && text.Length > 4000)
            {
                return BadRequest(new { saved = false, message = "The answer is too long." });
            }

            if (string.IsNullOrEmpty(text))
            {
                text = null;
            }
        }
        else
        {
            if (!string.IsNullOrEmpty(textAnswer))
            {
                return BadRequest(new { saved = false, message = "This question takes a selected option." });
            }

            // The option must belong to THIS question. null is allowed and means "clear my answer".
            if (selectedOptionId != null && !question.Options.Any(o => o.Id == selectedOptionId))
            {
                return BadRequest(new { saved = false, message = "That option does not belong to this question." });
            }

            optionId = selectedOptionId;
        }

        var answer = await db.Answers.FirstOrDefaultAsync(a => a.AttemptId == attempt.Id && a.QuestionId == question.Id);
        if (answer == null)
        {
            answer = new Answer { AttemptId = attempt.Id, QuestionId = question.Id };
            db.Answers.Add(answer);
        }

        answer.SelectedOptionId = optionId;
        answer.TextAnswer = text;
        answer.SavedAt = now;

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsDuplicateAnswer(ex))
        {
            // Two autosaves raced and the unique index stopped the second insert. Update the winner's row.
            db.ChangeTracker.Clear();
            var existing = await db.Answers.FirstAsync(a => a.AttemptId == attemptId && a.QuestionId == questionId);
            existing.SelectedOptionId = optionId;
            existing.TextAnswer = text;
            existing.SavedAt = now;
            await db.SaveChangesAsync();
        }

        return Json(new
        {
            saved = true,
            secondsLeft = AttemptClock.SecondsRemaining(attempt.DeadlineAt, now)
        });
    }

    private const long MaxSnapshotBytes = 2 * 1024 * 1024; // 2 MB is plenty for one JPEG frame

    // POST: /Attempts/ProctorEvent
    // The browser reports what it saw, and may include one still frame as evidence.
    // This endpoint decides what happens as a result: it scores the event, saves the
    // frame to blob storage if one was sent, and if the running total crosses the exam's
    // threshold, it terminates the attempt right here. The browser never makes that call itself.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxSnapshotBytes + 4096)]
    public async Task<IActionResult> ProctorEvent(int attemptId, ProctorEventType type, string? details, IFormFile? snapshot)
    {
        var attempt = await GetOwnAttemptAsync(attemptId, includeExam: true);
        if (attempt == null)
        {
            return NotFound();
        }

        var now = DateTime.UtcNow;
        await CloseIfOverdueAsync(attempt, now);

        var snapshotPath = await SaveSnapshotIfValidAsync(snapshot);

        if (attempt.Status != AttemptStatus.InProgress)
        {
            // The attempt already ended for some other reason. Still worth a log line:
            // this event genuinely happened, even if it can no longer change anything.
            db.ProctorEvents.Add(new ProctorEvent
            {
                AttemptId = attempt.Id,
                Type = type,
                OccurredAt = now,
                SeverityPoints = SeverityService.PointsFor(type),
                Details = details,
                SnapshotPath = snapshotPath
            });
            await db.SaveChangesAsync();

            return Json(new { recorded = true, terminated = false, status = attempt.Status.ToString() });
        }

        var points = SeverityService.PointsFor(type);

        db.ProctorEvents.Add(new ProctorEvent
        {
            AttemptId = attempt.Id,
            Type = type,
            OccurredAt = now,
            SeverityPoints = points,
            Details = details,
            SnapshotPath = snapshotPath
        });

        attempt.SeverityScore = SeverityService.RunningTotal(attempt.SeverityScore, type);

        var terminated = false;
        if (SeverityService.ShouldAutoSubmit(attempt.SeverityScore, attempt.Exam!.SeverityThreshold))
        {
            // Reversible by a teacher, per rule 3: FinalizeAttemptAsync only sets a status
            // and grades whatever was answered so far. Nothing here is a deletion.
            await FinalizeAttemptAsync(attempt, AttemptStatus.ProctorTerminated, now);
            terminated = true;
        }
        else
        {
            await db.SaveChangesAsync();
        }

        return Json(new
        {
            recorded = true,
            terminated,
            severityScore = attempt.SeverityScore,
            threshold = attempt.Exam.SeverityThreshold
        });
    }

    private const long MaxLiveSnapshotBytes = 1 * 1024 * 1024; // smaller cap: frequent, low-stakes frames

    // POST: /Attempts/LiveSnapshot
    // A lightweight "what does this student look like right now" frame, separate from
    // the evidence log above. Always overwrites the same blob per attempt — nothing here
    // is kept permanently, and no ProctorEvent row is created. This is purely what the
    // teacher's live monitoring grid reads from.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxLiveSnapshotBytes + 4096)]
    public async Task<IActionResult> LiveSnapshot(int attemptId, IFormFile? snapshot)
    {
        var attempt = await GetOwnAttemptAsync(attemptId);
        if (attempt == null || attempt.Status != AttemptStatus.InProgress)
        {
            return NotFound();
        }

        if (snapshot == null || snapshot.Length == 0 || snapshot.Length > MaxLiveSnapshotBytes)
        {
            return BadRequest();
        }

        if (!string.Equals(snapshot.ContentType, "image/jpeg", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest();
        }

        // Fixed name per attempt: every upload overwrites the one before it.
        var blobName = $"{attemptId}.jpg";

        await using var stream = snapshot.OpenReadStream();
        await blobStorage.UploadAsync(LiveSnapshotsContainer, blobName, stream, "image/jpeg");

        return Ok();
    }

    // GET: /Attempts/Messages?attemptId=7&afterId=0
    // Polled periodically by the student's Take page. Returns every message in
    // the thread with Id greater than afterId, so the client only ever asks for
    // "what's new" instead of re-fetching the whole history each time.
    [HttpGet]
    public async Task<IActionResult> Messages(int attemptId, int afterId = 0)
    {
        var attempt = await GetOwnAttemptAsync(attemptId);
        if (attempt == null)
        {
            return NotFound();
        }

        var messages = await db.AttemptMessages
            .Where(m => m.AttemptId == attemptId && m.Id > afterId)
            .OrderBy(m => m.SentAt)
            .ToListAsync();

        // Anything from the teacher that's reaching the student for the first time
        // counts as read the moment it's actually delivered here.
        var unreadFromTeacher = messages.Where(m => m.FromTeacher && !m.Read).ToList();
        if (unreadFromTeacher.Count > 0)
        {
            foreach (var m in unreadFromTeacher) m.Read = true;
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

    // POST: /Attempts/SendMessage
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendMessage(int attemptId, string text)
    {
        var attempt = await GetOwnAttemptAsync(attemptId);
        if (attempt == null)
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
            FromTeacher = false,
            Text = text,
            SentAt = DateTime.UtcNow,
            Read = false
        });
        await db.SaveChangesAsync();

        return Ok();
    }

    // Stored as a fresh GUID filename, same pattern as question papers: the browser's
    // own filename is never trusted or written to disk. A missing, oversized, or
    // non-image snapshot just means the event is logged with no photo, never an error
    // that would block the event itself from being recorded.
    private async Task<string?> SaveSnapshotIfValidAsync(IFormFile? snapshot)
    {
        if (snapshot == null || snapshot.Length == 0 || snapshot.Length > MaxSnapshotBytes)
        {
            return null;
        }

        if (!string.Equals(snapshot.ContentType, "image/jpeg", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var storedName = Guid.NewGuid().ToString("N") + ".jpg";

        await using var stream = snapshot.OpenReadStream();
        await blobStorage.UploadAsync(SnapshotsContainer, storedName, stream, "image/jpeg");

        return storedName;
    }

    // POST: /Attempts/Submit
    // Ends the attempt. Safe to call twice.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int attemptId)
    {
        var attempt = await GetOwnAttemptAsync(attemptId);
        if (attempt == null)
        {
            return NotFound();
        }

        var now = DateTime.UtcNow;

        if (attempt.Status == AttemptStatus.InProgress)
        {
            var finalStatus = AttemptClock.IsExpired(attempt.DeadlineAt, now)
                ? AttemptStatus.TimedOut
                : AttemptStatus.Submitted;

            await FinalizeAttemptAsync(attempt, finalStatus, now);
        }

        return RedirectToAction(nameof(Take), new { id = attempt.Id });
    }

    // ---- Helpers ----

    // A student can only ever load their own attempt. Any other id looks like it doesn't exist.
    private async Task<Attempt?> GetOwnAttemptAsync(int id, bool includeExam = false)
    {
        var studentId = userManager.GetUserId(User)!;

        IQueryable<Attempt> query = db.Attempts;
        if (includeExam)
        {
            query = query.Include(a => a.Exam);
        }

        return await query.FirstOrDefaultAsync(a => a.Id == id && a.StudentId == studentId);
    }

    // Closes an attempt whose deadline plus grace has passed. Runs on every request that touches an attempt,
    // so no background job is needed for correctness.
    private async Task<bool> CloseIfOverdueAsync(Attempt attempt, DateTime now)
    {
        if (attempt.Status != AttemptStatus.InProgress || AttemptClock.CanAcceptSave(attempt.DeadlineAt, now))
        {
            return false;
        }

        await FinalizeAttemptAsync(attempt, AttemptStatus.TimedOut, attempt.DeadlineAt);
        return true;
    }

    // The one place an attempt actually ends, reached from both a student's own Submit click
    // and an overdue attempt being closed automatically. Grades MultipleChoice/TrueFalse
    // immediately; ShortAnswer questions are left ungraded for a teacher to mark later.
    private async Task FinalizeAttemptAsync(Attempt attempt, AttemptStatus finalStatus, DateTime submittedAt)
    {
        var questions = await db.Questions
            .Where(q => q.ExamId == attempt.ExamId)
            .Include(q => q.Options)
            .ToListAsync();

        var gradable = questions.Select(q => new GradableQuestion(
            q.Id,
            q.Type,
            q.Points,
            q.Options.FirstOrDefault(o => o.IsCorrect)?.Id
        )).ToList();

        var existingAnswers = await db.Answers
            .Where(a => a.AttemptId == attempt.Id)
            .ToListAsync();

        var submitted = existingAnswers.Select(a =>
            new SubmittedAnswer(a.QuestionId, a.SelectedOptionId, a.TextAnswer)).ToList();

        var graded = GradingService.Grade(gradable, submitted);

        // Write each grade back onto the actual Answer row a student already has.
        // A question left entirely blank has no Answer row yet; give it one now,
        // so a blank MCQ question is recorded as a real zero, not silently missing.
        foreach (var g in graded)
        {
            var answer = existingAnswers.FirstOrDefault(a => a.QuestionId == g.QuestionId);
            if (answer == null)
            {
                answer = new Answer { AttemptId = attempt.Id, QuestionId = g.QuestionId, SavedAt = submittedAt };
                db.Answers.Add(answer);
            }

            answer.PointsAwarded = g.PointsAwarded;
            answer.IsGraded = g.IsGraded;
        }

        attempt.Status = finalStatus;
        attempt.SubmittedAt = submittedAt;
        attempt.TotalScore = GradingService.TotalScore(graded);

        await db.SaveChangesAsync();
    }

    private sealed record Lookup(Exam? Exam, Attempt? ExistingAttempt, string? Problem);

    private async Task<Lookup> LookupAsync(string code)
    {
        code = code.Trim();

        // A draft exam gets the same answer as a code that doesn't exist.
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.AccessCode == code && e.IsPublished);
        if (exam == null)
        {
            return new Lookup(null, null, "No exam found for that code. Check it and try again.");
        }

        var studentId = userManager.GetUserId(User)!;
        var existing = await db.Attempts.FirstOrDefaultAsync(a => a.ExamId == exam.Id && a.StudentId == studentId);
        if (existing != null)
        {
            return new Lookup(exam, existing, null);
        }

        // Restriction check. An existing attempt (above) always bypasses this: a student who
        // already started before being removed from the list can still reach their own attempt.
        if (exam.EnrollmentRestricted)
        {
            var student = await userManager.GetUserAsync(User);
            var studentEmail = student?.Email?.ToLowerInvariant();

            // No stored RegistrationNumber on IdentityUser directly — matched via StudentProfile.
            var studentProfile = await db.StudentProfiles.FirstOrDefaultAsync(p => p.UserId == studentId);
            var studentReg = studentProfile?.RegistrationNumber?.Trim();

            var isEnrolled = await db.ExamEnrollments.AnyAsync(en =>
                en.ExamId == exam.Id
                && (
                    (studentEmail != null && en.StudentEmail != null && en.StudentEmail.ToLower() == studentEmail)
                    || (studentReg != null && en.RegistrationNumber != null && en.RegistrationNumber == studentReg)
                ));

            if (!isEnrolled)
            {
                return new Lookup(exam, null, "You are not enrolled for this exam. Contact your teacher if you believe this is a mistake.");
            }
        }

        // StartsAt/EndsAt are now genuinely UTC in the database (ExamsController's
        // ResolveUtc converts the teacher's local input on save), so comparing
        // against UtcNow here is correct — same fix already applied to the
        // attempt-lifecycle clock (StartedAt/DeadlineAt) earlier.
        var now = DateTime.UtcNow;

        if (now < exam.StartsAt)
        {
            return new Lookup(exam, null, $"This exam opens on {exam.StartsAt:MMM d, yyyy h:mm tt} UTC.");
        }

        if (now > exam.EndsAt)
        {
            return new Lookup(exam, null, "This exam has closed.");
        }


        // Exam exists, student is enrolled, and we're inside the scheduled window.
        return new Lookup(exam, null, null);
    }

    private static bool IsDuplicateAttempt(DbUpdateException ex) =>
        ex.InnerException is Microsoft.Data.SqlClient.SqlException sql
        && sql.Number is 2601 or 2627
        && sql.Message.Contains("IX_Attempts_ExamId_StudentId");

    private static bool IsDuplicateAnswer(DbUpdateException ex) =>
        ex.InnerException is Microsoft.Data.SqlClient.SqlException sql
        && sql.Number is 2601 or 2627
        && sql.Message.Contains("IX_Answers_AttemptId_QuestionId");
}