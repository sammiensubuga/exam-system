using System.Diagnostics;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models;
using ExamSystem.Web.Services;

namespace ExamSystem.Web.Controllers;

public class HomeController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager) : Controller
{
    public async Task<IActionResult> Index()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            if (User.IsInRole("Teacher"))
            {
                return View(new HomeIndexViewModel { Teacher = await BuildTeacherDashboardAsync() });
            }

            if (User.IsInRole("Student"))
            {
                return View(new HomeIndexViewModel { Student = await BuildStudentDashboardAsync() });
            }
        }

        return View((HomeIndexViewModel?)null);
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    // Real name from the profile created at signup, falling back to an email-derived
    // guess only for accounts that predate StudentProfile (the three seeded test
    // accounts from DbSeeder, which never went through the Register flow).
    private async Task<string> DisplayNameAsync(string userId, string? email)
    {
        var profile = await db.StudentProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
        return !string.IsNullOrWhiteSpace(profile?.FullName)
            ? profile.FullName
            : DisplayNameHelper.FromEmail(email);
    }

    private async Task<TeacherDashboardViewModel> BuildTeacherDashboardAsync()
    {
        var teacherId = userManager.GetUserId(User)!;

        var examIds = await db.Exams
            .Where(e => e.TeacherId == teacherId)
            .Select(e => e.Id)
            .ToListAsync();

        var examCount = examIds.Count;
        var publishedCount = await db.Exams.CountAsync(e => e.TeacherId == teacherId && e.IsPublished);
        var attemptCount = await db.Attempts.CountAsync(a => examIds.Contains(a.ExamId));

        var attentionItems = new List<AttentionItem>();

        var flagged = await db.Attempts
            .Where(a => examIds.Contains(a.ExamId) && a.Status == AttemptStatus.ProctorTerminated)
            .Include(a => a.Exam)
            .OrderByDescending(a => a.SubmittedAt)
            .Take(5)
            .ToListAsync();

        foreach (var a in flagged)
        {
            attentionItems.Add(new AttentionItem
            {
                ExamTitle = a.Exam!.Title,
                ExamId = a.ExamId,
                AttemptId = a.Id,
                IsUrgent = true,
                Message = $"Proctoring flagged an attempt (severity {a.SeverityScore}/{a.Exam.SeverityThreshold})"
            });
        }

        var gradingByExam = await db.Attempts
            .Where(a => examIds.Contains(a.ExamId) && a.Status != AttemptStatus.InProgress)
            .Where(a => a.Answers.Any(ans => !ans.IsGraded))
            .Include(a => a.Exam)
            .GroupBy(a => new { a.ExamId, a.Exam!.Title })
            .Select(g => new { g.Key.ExamId, g.Key.Title, Count = g.Count() })
            .ToListAsync();

        var needsGradingCount = gradingByExam.Sum(g => g.Count);

        foreach (var g in gradingByExam)
        {
            attentionItems.Add(new AttentionItem
            {
                ExamTitle = g.Title,
                ExamId = g.ExamId,
                IsUrgent = false,
                Message = $"{g.Count} attempt(s) have ungraded short answers"
            });
        }

        var recentExams = await db.Exams
            .Where(e => e.TeacherId == teacherId)
            .OrderByDescending(e => e.StartsAt)
            .Take(5)
            .ToListAsync();

        return new TeacherDashboardViewModel
        {
            TeacherName = await DisplayNameAsync(teacherId, User.Identity?.Name),
            ExamCount = examCount,
            PublishedCount = publishedCount,
            AttemptCount = attemptCount,
            NeedsGradingCount = needsGradingCount,
            AttentionItems = attentionItems,
            RecentExams = recentExams
        };
    }

    private async Task<StudentDashboardViewModel> BuildStudentDashboardAsync()
    {
        var studentId = userManager.GetUserId(User)!;
        var studentEmail = User.Identity?.Name?.ToLowerInvariant();

        var attempts = await db.Attempts
            .Where(a => a.StudentId == studentId)
            .Include(a => a.Exam)
            .OrderByDescending(a => a.SubmittedAt ?? a.StartedAt)
            .ToListAsync();

        var attemptedExamIds = attempts.Select(a => a.ExamId).ToHashSet();

        var maxByExam = await db.Questions
            .Where(q => attemptedExamIds.Contains(q.ExamId))
            .GroupBy(q => q.ExamId)
            .Select(g => new { ExamId = g.Key, Max = g.Sum(q => q.Points) })
            .ToDictionaryAsync(x => x.ExamId, x => x.Max);

        var rows = attempts.Take(8).Select(a =>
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

        // Upcoming: published, still open, not already attempted, and — if the exam
        // restricts enrollment — this student is actually on that list.
        var now = DateTime.UtcNow;
        var studentProfile = await db.StudentProfiles.FirstOrDefaultAsync(p => p.UserId == studentId);
        var studentReg = studentProfile?.RegistrationNumber?.Trim();

        var candidates = await db.Exams
            .Where(e => e.IsPublished && e.EndsAt > now && !attemptedExamIds.Contains(e.Id))
            .OrderBy(e => e.StartsAt)
            .ToListAsync();

        var upcoming = new List<UpcomingExamRow>();
        foreach (var exam in candidates)
        {
            if (exam.EnrollmentRestricted)
            {
                var isEnrolled = await db.ExamEnrollments.AnyAsync(en =>
                    en.ExamId == exam.Id
                    && (
                        (studentEmail != null && en.StudentEmail != null && en.StudentEmail.ToLower() == studentEmail)
                        || (studentReg != null && en.RegistrationNumber != null && en.RegistrationNumber == studentReg)
                    ));

                if (!isEnrolled) continue;
            }

            upcoming.Add(new UpcomingExamRow
            {
                ExamTitle = exam.Title,
                AccessCode = exam.AccessCode,
                StartsAt = exam.StartsAt,
                EndsAt = exam.EndsAt
            });

            if (upcoming.Count >= 5) break;
        }

        return new StudentDashboardViewModel
        {
            StudentName = await DisplayNameAsync(studentId, User.Identity?.Name),
            AttemptsCount = attempts.Count,
            CompletedCount = attempts.Count(a => a.Status != AttemptStatus.InProgress),
            RecentAttempts = rows,
            UpcomingExams = upcoming
        };
    }
}