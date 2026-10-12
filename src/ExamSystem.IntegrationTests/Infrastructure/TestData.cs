using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ExamSystem.Web.Models;

namespace ExamSystem.IntegrationTests.Infrastructure;

public record TestUser(string Id, string Email, string Password, string Role);

// Builds test data directly in the class's database. Users go through the app's own
// UserManager (so password hashing and roles are real); everything else is plain EF rows,
// which keeps each test's setup short and makes the "before" state explicit.
public class TestData(ExamAppFactory factory)
{
    // Students also get the StudentProfile row that AccountController.Register creates.
    public async Task<TestUser> CreateUserAsync(string role, string? registrationNumber = null)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.invalid";
        // Generated at runtime, meets the default Identity rules, never written anywhere.
        var password = $"Aa1!{Guid.NewGuid():N}";

        using var scope = factory.Services.CreateScope();
        var users = factory.UserManager(scope);

        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        Check(await users.CreateAsync(user, password), "create user");
        Check(await users.AddToRoleAsync(user, role), "add role");

        await using var db = factory.CreateDbContext();
        db.StudentProfiles.Add(new StudentProfile
        {
            UserId = user.Id,
            FullName = $"Test {role}",
            RegistrationNumber = role == "Student" ? registrationNumber ?? $"REG/{Guid.NewGuid():N}"[..20] : null
        });
        await db.SaveChangesAsync();

        return new TestUser(user.Id, email, password, role);
    }

    public Task<TestUser> TeacherAsync() => CreateUserAsync("Teacher");
    public Task<TestUser> StudentAsync() => CreateUserAsync("Student");

    // A published exam, open now, with no questions yet.
    public async Task<Exam> ExamAsync(TestUser teacher, Action<Exam>? configure = null)
    {
        var now = DateTime.UtcNow;
        var exam = new Exam
        {
            Title = $"Exam {Guid.NewGuid():N}"[..20],
            Description = "Integration test exam",
            TeacherId = teacher.Id,
            AccessCode = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
            DurationMinutes = 60,
            StartsAt = now.AddHours(-1),
            EndsAt = now.AddDays(1),
            IsPublished = true,
            SeverityThreshold = 100
        };
        configure?.Invoke(exam);

        await using var db = factory.CreateDbContext();
        db.Exams.Add(exam);
        await db.SaveChangesAsync();
        return exam;
    }

    // Options are (text, isCorrect) in display order.
    public async Task<Question> QuestionAsync(Exam exam, QuestionType type, int points, int order,
        params (string Text, bool IsCorrect)[] options)
    {
        var question = new Question
        {
            ExamId = exam.Id,
            Type = type,
            Text = $"Question {order}",
            Points = points,
            Order = order,
            Options = options.Select((o, i) => new Option { Text = o.Text, IsCorrect = o.IsCorrect, Order = i + 1 }).ToList()
        };

        await using var db = factory.CreateDbContext();
        db.Questions.Add(question);
        await db.SaveChangesAsync();
        return question;
    }

    public Task<Question> MultipleChoiceAsync(Exam exam, int points, int order, int correctIndex, int optionCount = 4) =>
        QuestionAsync(exam, QuestionType.MultipleChoice, points, order,
            Enumerable.Range(0, optionCount).Select(i => ($"Choice {order}-{(char)('A' + i)}", i == correctIndex)).ToArray());

    public Task<Question> TrueFalseAsync(Exam exam, int points, int order, bool answerIsTrue) =>
        QuestionAsync(exam, QuestionType.TrueFalse, points, order, ("True", answerIsTrue), ("False", !answerIsTrue));

    public Task<Question> ShortAnswerAsync(Exam exam, int points, int order) =>
        QuestionAsync(exam, QuestionType.ShortAnswer, points, order);

    // An attempt created directly, as POST /Attempts/Start would, but with times the test chooses.
    // Times in the past are how deadline rules are tested without touching the app's clock.
    public async Task<Attempt> AttemptAsync(Exam exam, TestUser student, Action<Attempt>? configure = null)
    {
        var now = DateTime.UtcNow;
        var attempt = new Attempt
        {
            ExamId = exam.Id,
            StudentId = student.Id,
            StartedAt = now,
            DeadlineAt = now.AddMinutes(exam.DurationMinutes),
            Status = AttemptStatus.InProgress
        };
        configure?.Invoke(attempt);

        await using var db = factory.CreateDbContext();
        db.Attempts.Add(attempt);
        await db.SaveChangesAsync();
        return attempt;
    }

    public async Task<Attempt> ReloadAttemptAsync(int attemptId)
    {
        await using var db = factory.CreateDbContext();
        return await db.Attempts.AsNoTracking().Include(a => a.Answers).SingleAsync(a => a.Id == attemptId);
    }

    public async Task UpdateAsync<T>(T entity) where T : class
    {
        await using var db = factory.CreateDbContext();
        db.Update(entity);
        await db.SaveChangesAsync();
    }

    private static void Check(IdentityResult result, string what)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Test setup could not {what}: " +
                string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}
