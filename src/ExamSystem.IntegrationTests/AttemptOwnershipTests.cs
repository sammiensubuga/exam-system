using System.Net;
using System.Text;

using Microsoft.EntityFrameworkCore;

using ExamSystem.IntegrationTests.Infrastructure;
using ExamSystem.Web.Models;

namespace ExamSystem.IntegrationTests;

// Built fresh for every test so one request can never affect another.
public class AttemptScenario
{
    public TestUser StudentA { get; private set; } = null!;
    public TestUser StudentB { get; private set; } = null!;
    public Exam Exam { get; private set; } = null!;
    public Exam ReleasedExam { get; private set; } = null!;
    public Question Question { get; private set; } = null!;
    public Attempt InProgress { get; private set; } = null!;
    public Attempt Finished { get; private set; } = null!;

    public int[] ExamIds => [Exam.Id, ReleasedExam.Id];

    public static async Task<AttemptScenario> CreateAsync(ExamAppFactory app)
    {
        var s = new AttemptScenario();
        await s.BuildAsync(app);
        return s;
    }

    private async Task BuildAsync(ExamAppFactory app)
    {
        var data = app.Data;
        var blobs = app.Blobs;

        var teacher = await data.TeacherAsync();
        StudentA = await data.StudentAsync();
        StudentB = await data.StudentAsync();

        var paper = $"{Guid.NewGuid():N}.pdf";
        await blobs.UploadAsync("papers", paper, new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4 test")), "application/pdf");

        // Student A's attempt in progress, on a proctored exam with a paper.
        Exam = await data.ExamAsync(teacher, e =>
        {
            e.ProctoringEnabled = true;
            e.PaperPath = paper;
            e.PaperFileName = "paper.pdf";
        });
        Question = await data.MultipleChoiceAsync(Exam, points: 2, order: 1, correctIndex: 0);
        InProgress = await data.AttemptAsync(Exam, StudentA);

        // Student A's finished attempt on an exam whose results are released, so its Result page is viewable.
        ReleasedExam = await data.ExamAsync(teacher, e => e.ResultsReleased = true);
        var q = await data.TrueFalseAsync(ReleasedExam, points: 1, order: 1, answerIsTrue: true);
        Finished = await data.AttemptAsync(ReleasedExam, StudentA, a =>
        {
            a.Status = AttemptStatus.Submitted;
            a.SubmittedAt = a.StartedAt.AddMinutes(5);
            a.TotalScore = 1;
            a.Answers.Add(new Answer { QuestionId = q.Id, SelectedOptionId = null, PointsAwarded = 1, IsGraded = true, SavedAt = a.StartedAt });
        });

        // Student B has an attempt of their own on the same exam, so B is a genuine participant.
        await data.AttemptAsync(Exam, StudentB);
    }
}

// A4: a student can only reach their own attempt. A5: state-changing posts need the anti-forgery token.
public class AttemptOwnershipTests(ExamAppFactory app) : IClassFixture<ExamAppFactory>
{
    private static Task<HttpResponseMessage> SendAsync(Browser browser, string request, AttemptScenario s)
    {
        var mine = s.InProgress.Id.ToString();
        return request switch
        {
            "GET /Attempts/Take/{a}" => browser.GetAsync($"/Attempts/Take/{mine}"),
            "GET /Attempts/Result/{a}" => browser.GetAsync($"/Attempts/Result/{s.Finished.Id}"),
            "GET /Attempts/Paper/{a}" => browser.GetAsync($"/Attempts/Paper/{mine}"),
            "GET /Attempts/Messages?attemptId={a}" => browser.GetAsync($"/Attempts/Messages?attemptId={mine}"),
            "POST /Attempts/Save" => browser.PostFormAsync("/Attempts/Save", new Dictionary<string, string?>
            {
                ["attemptId"] = mine,
                ["questionId"] = s.Question.Id.ToString(),
                ["selectedOptionId"] = s.Question.Options.First().Id.ToString()
            }),
            "POST /Attempts/Submit" => browser.PostFormAsync("/Attempts/Submit", new Dictionary<string, string?> { ["attemptId"] = mine }),
            "POST /Attempts/SendMessage" => browser.PostFormAsync("/Attempts/SendMessage", new Dictionary<string, string?>
            {
                ["attemptId"] = mine,
                ["text"] = "Message from student B"
            }),
            "POST /Attempts/ProctorEvent" => browser.PostMultipartAsync("/Attempts/ProctorEvent", new Dictionary<string, string>
            {
                ["attemptId"] = mine,
                ["type"] = nameof(ProctorEventType.MultipleFaces)
            }),
            "POST /Attempts/LiveSnapshot" => browser.PostMultipartAsync("/Attempts/LiveSnapshot",
                new Dictionary<string, string> { ["attemptId"] = mine },
                ("snapshot", "live.jpg", [0xFF, 0xD8, 0xFF, 0xD9], "image/jpeg")),
            _ => throw new ArgumentException($"Unknown request '{request}'.")
        };
    }

    [Theory]
    [InlineData("GET /Attempts/Take/{a}")]
    [InlineData("GET /Attempts/Result/{a}")]
    [InlineData("GET /Attempts/Paper/{a}")]
    [InlineData("GET /Attempts/Messages?attemptId={a}")]
    [InlineData("POST /Attempts/Save")]
    [InlineData("POST /Attempts/Submit")]
    [InlineData("POST /Attempts/SendMessage")]
    [InlineData("POST /Attempts/ProctorEvent")]
    [InlineData("POST /Attempts/LiveSnapshot")]
    public async Task A4_AttemptOwnership_OtherStudentIsRefused_AndDataIsUnchanged(string request)
    {
        var s = await AttemptScenario.CreateAsync(app);
        using var studentB = await Browser.LoggedInAsync(app, s.StudentB);
        var before = await DbState.OfExamsAsync(app, s.ExamIds);

        var response = await SendAsync(studentB, request, s);

        HttpAssert.Status(HttpStatusCode.NotFound, response, $"student B: {request}");
        Assert.Equal(before, await DbState.OfExamsAsync(app, s.ExamIds));
    }

    // Control: the same attempt pages DO open for their owner.
    [Theory]
    [InlineData("GET /Attempts/Take/{a}", HttpStatusCode.OK)]
    [InlineData("GET /Attempts/Result/{a}", HttpStatusCode.OK)]
    [InlineData("GET /Attempts/Paper/{a}", HttpStatusCode.Redirect)]
    [InlineData("GET /Attempts/Messages?attemptId={a}", HttpStatusCode.OK)]
    public async Task A4_Control_OwnerStudent_CanOpenTheSamePages(string request, HttpStatusCode expected)
    {
        var s = await AttemptScenario.CreateAsync(app);
        using var studentA = await Browser.LoggedInAsync(app, s.StudentA);

        HttpAssert.Status(expected, await SendAsync(studentA, request, s), $"student A: {request}");
    }

    [Fact]
    public async Task A5_AntiForgery_SaveWithoutToken_IsRejected_AndNothingIsSaved()
    {
        var s = await AttemptScenario.CreateAsync(app);
        using var studentA = await Browser.LoggedInAsync(app, s.StudentA);

        var response = await studentA.PostFormWithoutTokenAsync("/Attempts/Save", new Dictionary<string, string?>
        {
            ["attemptId"] = s.InProgress.Id.ToString(),
            ["questionId"] = s.Question.Id.ToString(),
            ["selectedOptionId"] = s.Question.Options.First().Id.ToString()
        });

        HttpAssert.Status(HttpStatusCode.BadRequest, response, "POST /Attempts/Save without token");
        await using var db = app.CreateDbContext();
        Assert.False(await db.Answers.AnyAsync(a => a.AttemptId == s.InProgress.Id));
    }

    [Fact]
    public async Task A5_AntiForgery_SubmitWithoutToken_IsRejected_AndAttemptStaysOpen()
    {
        var s = await AttemptScenario.CreateAsync(app);
        using var studentA = await Browser.LoggedInAsync(app, s.StudentA);

        var response = await studentA.PostFormWithoutTokenAsync("/Attempts/Submit",
            new Dictionary<string, string?> { ["attemptId"] = s.InProgress.Id.ToString() });

        HttpAssert.Status(HttpStatusCode.BadRequest, response, "POST /Attempts/Submit without token");
        Assert.Equal(AttemptStatus.InProgress, (await app.Data.ReloadAttemptAsync(s.InProgress.Id)).Status);
    }
}
