using System.Text.Json;

using Microsoft.EntityFrameworkCore;

namespace ExamSystem.IntegrationTests.Infrastructure;

// A plain-text picture of everything stored for some exams: the exams themselves, their
// questions and options, enrollments, attempts with answers, proctor events and messages,
// plus which blobs exist. Taken before and after a refused request; the two must be equal.
public static class DbState
{
    public static async Task<string> OfExamsAsync(ExamAppFactory app, params int[] examIds)
    {
        await using var db = app.CreateDbContext();

        var exams = await db.Exams.AsNoTracking()
            .Where(e => examIds.Contains(e.Id))
            .OrderBy(e => e.Id)
            .Select(e => new
            {
                e.Id, e.Title, e.Description, e.TeacherId, e.AccessCode, e.DurationMinutes, e.StartsAt, e.EndsAt,
                e.IsPublished, e.ProctoringEnabled, e.SeverityThreshold, e.ResultsReleased, e.PaperPath,
                e.PaperFileName, e.EnrollmentRestricted,
                Enrollments = e.Enrollments.OrderBy(x => x.Id).Select(x => new { x.Id, x.StudentEmail, x.RegistrationNumber }),
                Questions = e.Questions.OrderBy(q => q.Id).Select(q => new
                {
                    q.Id, q.Type, q.Text, q.Points, q.Order,
                    Options = q.Options.OrderBy(o => o.Id).Select(o => new { o.Id, o.Text, o.IsCorrect, o.Order })
                }),
                Attempts = e.Attempts.OrderBy(a => a.Id).Select(a => new
                {
                    a.Id, a.StudentId, a.StartedAt, a.DeadlineAt, a.SubmittedAt, a.Status, a.TotalScore,
                    a.SeverityScore, a.ReviewNote,
                    Answers = a.Answers.OrderBy(x => x.Id).Select(x => new
                    {
                        x.Id, x.QuestionId, x.SelectedOptionId, x.TextAnswer, x.PointsAwarded, x.IsGraded, x.SavedAt
                    }),
                    Events = a.ProctorEvents.OrderBy(x => x.Id).Select(x => new { x.Id, x.Type, x.SeverityPoints, x.SnapshotPath }),
                    Messages = a.Messages.OrderBy(x => x.Id).Select(x => new { x.Id, x.FromTeacher, x.Text, x.Read })
                })
            })
            .ToListAsync();

        var blobs = app.Blobs.Blobs.Keys.OrderBy(k => k.Container).ThenBy(k => k.Name).Select(k => $"{k.Container}/{k.Name}");

        return JsonSerializer.Serialize(new { exams, blobs }, new JsonSerializerOptions { WriteIndented = true });
    }
}
