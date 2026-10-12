using System.Net;

using Microsoft.EntityFrameworkCore;

using ExamSystem.IntegrationTests.Infrastructure;

namespace ExamSystem.IntegrationTests;

// E: seeding with demo accounts off; plus the real login form (with its anti-forgery token).
public class SeedingAndLoginTests(ExamAppFactory app) : IClassFixture<ExamAppFactory>
{
    private static readonly string[] DemoEmails =
        ["admin@examsystem.local", "teacher@examsystem.local", "student@examsystem.local"];

    [Fact]
    public async Task E_SeedingOff_AppStarts_ThreeRolesExist_NoDemoUsers()
    {
        using var browser = new Browser(app);
        HttpAssert.Status(HttpStatusCode.OK, await browser.GetAsync("/"), "GET / (app started)");

        await using var db = app.CreateDbContext();
        var roles = await db.Roles.Select(r => r.Name).OrderBy(n => n).ToListAsync();
        Assert.Equal(["Admin", "Student", "Teacher"], roles);

        var demoUsers = await db.Users.CountAsync(u => DemoEmails.Contains(u.Email!));
        Assert.Equal(0, demoUsers);
    }

    [Fact]
    public async Task Login_RealForm_WithAntiForgeryToken_SignsIn()
    {
        var teacher = await app.Data.TeacherAsync();
        using var browser = new Browser(app);

        var response = await browser.SubmitLoginFormAsync(teacher.Email, teacher.Password);

        HttpAssert.RedirectsTo("/", response, "POST /Account/Login");
        // Signed in: a Teacher-only page now answers 200 instead of redirecting to login.
        HttpAssert.Status(HttpStatusCode.OK, await browser.GetAsync("/Exams"), "GET /Exams after login");
    }

    [Fact]
    public async Task Login_RealForm_WrongPassword_IsRejected()
    {
        var teacher = await app.Data.TeacherAsync();
        using var browser = new Browser(app);

        var response = await browser.SubmitLoginFormAsync(teacher.Email, teacher.Password + "x");

        HttpAssert.Status(HttpStatusCode.OK, response, "POST /Account/Login (wrong password re-shows the form)");
        HttpAssert.RedirectsTo("/Account/Login", await browser.GetAsync("/Exams"), "GET /Exams still anonymous");
    }

    [Fact]
    public async Task Login_WithoutAntiForgeryToken_IsRejected()
    {
        var teacher = await app.Data.TeacherAsync();
        using var browser = new Browser(app);
        await browser.GetAsync("/Account/Login"); // gets the anti-forgery cookie, but the token is not sent

        var response = await browser.PostFormWithoutTokenAsync("/Account/Login", new Dictionary<string, string?>
        {
            ["Email"] = teacher.Email,
            ["Password"] = teacher.Password
        });

        HttpAssert.Status(HttpStatusCode.BadRequest, response, "POST /Account/Login without token");
    }
}
