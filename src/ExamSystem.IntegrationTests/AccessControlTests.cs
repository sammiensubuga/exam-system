using ExamSystem.IntegrationTests.Infrastructure;

namespace ExamSystem.IntegrationTests;

// A1, A2: every controller action needs an [Authorize] rule, and roles are enforced.
public class AccessControlTests(ExamAppFactory app) : IClassFixture<ExamAppFactory>
{
    [Theory]
    [InlineData("/Exams")]
    [InlineData("/Attempts/Enter")]
    [InlineData("/Results?examId=1")]
    [InlineData("/Monitor/Live/1")]
    [InlineData("/Questions?examId=1")]
    [InlineData("/Enrollment/Manage/1")]
    public async Task A1_Anonymous_IsRedirectedToLogin(string url)
    {
        using var browser = new Browser(app);

        HttpAssert.RedirectsTo("/Account/Login", await browser.GetAsync(url), $"anonymous GET {url}");
    }

    [Theory]
    [InlineData("/Exams")]
    [InlineData("/Exams/Create")]
    [InlineData("/Results?examId=1")]
    [InlineData("/Monitor/Live/1")]
    [InlineData("/Questions?examId=1")]
    [InlineData("/Enrollment/Manage/1")]
    public async Task A2_Student_IsDeniedTeacherPages(string url)
    {
        using var browser = await Browser.LoggedInAsync(app, await app.Data.StudentAsync());

        HttpAssert.RedirectsTo("/Account/AccessDenied", await browser.GetAsync(url), $"student GET {url}");
    }

    [Theory]
    [InlineData("/Attempts/Enter")]
    [InlineData("/Attempts/Results")]
    [InlineData("/Attempts/Take/1")]
    public async Task A2_Teacher_IsDeniedStudentPages(string url)
    {
        using var browser = await Browser.LoggedInAsync(app, await app.Data.TeacherAsync());

        HttpAssert.RedirectsTo("/Account/AccessDenied", await browser.GetAsync(url), $"teacher GET {url}");
    }
}
