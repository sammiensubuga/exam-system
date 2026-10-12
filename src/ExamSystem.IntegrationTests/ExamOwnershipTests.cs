using System.Net;
using System.Text;

using ExamSystem.IntegrationTests.Infrastructure;
using ExamSystem.Web.Models;

namespace ExamSystem.IntegrationTests;

// Teacher A's data, built fresh for every test so one request can never affect another:
// three exams that between them make every teacher action meaningful (a draft to publish,
// an open exam to unpublish, a live proctored exam with a submitted attempt to view results
// of, grade, monitor and message).
public class OwnershipScenario
{
    public TestUser TeacherA { get; private set; } = null!;
    public TestUser TeacherB { get; private set; } = null!;
    public TestUser Student { get; private set; } = null!;
    public Exam Draft { get; private set; } = null!;
    public Exam Open { get; private set; } = null!;
    public Exam Live { get; private set; } = null!;
    public Question DraftQuestion { get; private set; } = null!;
    public Question LiveShortAnswer { get; private set; } = null!;
    public Attempt LiveAttempt { get; private set; } = null!;

    public int[] AllExamIds => [Draft.Id, Open.Id, Live.Id];

    public static async Task<OwnershipScenario> CreateAsync(ExamAppFactory app)
    {
        var s = new OwnershipScenario();
        await s.BuildAsync(app);
        return s;
    }

    private async Task BuildAsync(ExamAppFactory app)
    {
        var data = app.Data;
        var blobs = app.Blobs;

        TeacherA = await data.TeacherAsync();
        TeacherB = await data.TeacherAsync();
        Student = await data.StudentAsync();

        // Draft: unpublished, has a question and a paper, so the owner could publish, edit or delete it.
        var paper = $"{Guid.NewGuid():N}.pdf";
        await blobs.UploadAsync("papers", paper, new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4 test")), "application/pdf");
        Draft = await data.ExamAsync(TeacherA, e =>
        {
            e.IsPublished = false;
            e.PaperPath = paper;
            e.PaperFileName = "paper.pdf";
        });
        DraftQuestion = await data.MultipleChoiceAsync(Draft, points: 2, order: 1, correctIndex: 1);

        // Open: published, no attempts and results released, so the owner could unpublish or un-release it.
        Open = await data.ExamAsync(TeacherA, e => e.ResultsReleased = true);
        await data.TrueFalseAsync(Open, points: 1, order: 1, answerIsTrue: true);

        // Live: proctored, published, with a submitted attempt whose short answer is ungraded.
        Live = await data.ExamAsync(TeacherA, e => e.ProctoringEnabled = true);
        LiveShortAnswer = await data.ShortAnswerAsync(Live, points: 5, order: 1);
        LiveAttempt = await data.AttemptAsync(Live, Student, a =>
        {
            a.Status = AttemptStatus.Submitted;
            a.SubmittedAt = a.StartedAt.AddMinutes(10);
            a.Answers.Add(new Answer { QuestionId = LiveShortAnswer.Id, TextAnswer = "An answer", SavedAt = a.StartedAt });
            a.Messages.Add(new AttemptMessage { FromTeacher = false, Text = "Hello", SentAt = a.StartedAt, Read = false });
        });
    }
}

// A3: a teacher can only see and change their own exams. Teacher B is refused every action on
// Teacher A's exams, and nothing stored for those exams changes.
public class ExamOwnershipTests(ExamAppFactory app) : IClassFixture<ExamAppFactory>
{
    private record Request(string Method, string Url, Dictionary<string, string?>? Form = null, bool Multipart = false);

    private static Request Build(string name, OwnershipScenario s)
    {
        var draft = s.Draft.Id;
        var open = s.Open.Id;
        var live = s.Live.Id;
        var question = s.DraftQuestion.Id;
        var attempt = s.LiveAttempt.Id;

        var examForm = new Dictionary<string, string?>
        {
            ["Id"] = draft.ToString(),
            ["Title"] = "Changed by teacher B",
            ["AccessCode"] = "STOLEN" + draft,
            ["DurationMinutes"] = "30",
            ["StartsAt"] = DateTime.UtcNow.AddHours(-1).ToString("s"),
            ["EndsAt"] = DateTime.UtcNow.AddDays(2).ToString("s"),
            ["SeverityThreshold"] = "100"
        };

        return name switch
        {
            // Exams
            "GET /Exams/Edit/{draft}" => new("GET", $"/Exams/Edit/{draft}"),
            "POST /Exams/Edit/{draft}" => new("POST", $"/Exams/Edit/{draft}", examForm),
            "GET /Exams/Delete/{draft}" => new("GET", $"/Exams/Delete/{draft}"),
            "POST /Exams/Delete/{draft}" => new("POST", $"/Exams/Delete/{draft}"),
            "POST /Exams/Publish/{draft}" => new("POST", $"/Exams/Publish/{draft}"),
            "POST /Exams/Unpublish/{open}" => new("POST", $"/Exams/Unpublish/{open}"),
            "GET /Exams/Paper/{draft}" => new("GET", $"/Exams/Paper/{draft}"),
            // Results
            "GET /Results?examId={live}" => new("GET", $"/Results?examId={live}"),
            "GET /Results/ExportCsv?examId={live}" => new("GET", $"/Results/ExportCsv?examId={live}"),
            "GET /Results/Attempt/{attempt}" => new("GET", $"/Results/Attempt/{attempt}"),
            "POST /Results/GradeShortAnswer" => new("POST", "/Results/GradeShortAnswer", new()
            {
                ["attemptId"] = attempt.ToString(),
                ["questionId"] = s.LiveShortAnswer.Id.ToString(),
                ["points"] = "5"
            }),
            "POST /Results/ReleaseResults {live}" => new("POST", "/Results/ReleaseResults", new() { ["examId"] = live.ToString() }),
            "POST /Results/UnreleaseResults {open}" => new("POST", "/Results/UnreleaseResults", new() { ["examId"] = open.ToString() }),
            // Questions
            "GET /Questions?examId={draft}" => new("GET", $"/Questions?examId={draft}"),
            "GET /Questions/Create?examId={draft}" => new("GET", $"/Questions/Create?examId={draft}"),
            "POST /Questions/Create" => new("POST", "/Questions/Create", new()
            {
                ["ExamId"] = draft.ToString(),
                ["Type"] = nameof(QuestionType.ShortAnswer),
                ["Text"] = "Injected by teacher B",
                ["Points"] = "1",
                ["Order"] = "9"
            }),
            "GET /Questions/Edit/{question}" => new("GET", $"/Questions/Edit/{question}"),
            "POST /Questions/Edit/{question}" => new("POST", $"/Questions/Edit/{question}", new()
            {
                ["Id"] = question.ToString(),
                ["ExamId"] = draft.ToString(),
                ["Type"] = nameof(QuestionType.ShortAnswer),
                ["Text"] = "Changed by teacher B",
                ["Points"] = "1",
                ["Order"] = "1"
            }),
            "POST /Questions/Delete/{question}" => new("POST", $"/Questions/Delete/{question}"),
            "POST /Questions/GenerateAnswerSheet" => new("POST", "/Questions/GenerateAnswerSheet", new()
            {
                ["ExamId"] = draft.ToString(),
                ["Count"] = "3",
                ["StartAt"] = "1",
                ["PointsEach"] = "1"
            }),
            // Enrollment
            "GET /Enrollment/Manage/{draft}" => new("GET", $"/Enrollment/Manage/{draft}"),
            "POST /Enrollment/Save" => new("POST", "/Enrollment/Save", new()
            {
                ["examId"] = draft.ToString(),
                ["enrollmentRestricted"] = "true",
                ["emailList"] = "someone@test.invalid"
            }),
            "POST /Enrollment/UploadCsv" => new("POST", "/Enrollment/UploadCsv", new()
            {
                ["examId"] = draft.ToString(),
                ["enrollmentRestricted"] = "true"
            }, Multipart: true),
            // Live monitoring and messages
            "GET /Monitor/Live/{live}" => new("GET", $"/Monitor/Live/{live}"),
            "GET /Monitor/Feed/{live}" => new("GET", $"/Monitor/Feed/{live}"),
            "GET /Monitor/Messages?attemptId={attempt}" => new("GET", $"/Monitor/Messages?attemptId={attempt}"),
            "POST /Monitor/SendMessage" => new("POST", "/Monitor/SendMessage", new()
            {
                ["attemptId"] = attempt.ToString(),
                ["text"] = "Message from teacher B"
            }),
            _ => throw new ArgumentException($"Unknown request '{name}'.")
        };
    }

    private static async Task<HttpResponseMessage> SendAsync(Browser browser, Request request)
    {
        if (request.Method == "GET")
        {
            return await browser.GetAsync(request.Url);
        }

        if (request.Multipart)
        {
            var csv = Encoding.UTF8.GetBytes("Email,RegistrationNumber\nsomeone@test.invalid,\n");
            return await browser.PostMultipartAsync(request.Url,
                request.Form!.ToDictionary(f => f.Key, f => f.Value!),
                ("csvFile", "list.csv", csv, "text/csv"));
        }

        return await browser.PostFormAsync(request.Url, request.Form);
    }

    [Theory]
    [InlineData("GET /Exams/Edit/{draft}")]
    [InlineData("POST /Exams/Edit/{draft}")]
    [InlineData("GET /Exams/Delete/{draft}")]
    [InlineData("POST /Exams/Delete/{draft}")]
    [InlineData("POST /Exams/Publish/{draft}")]
    [InlineData("POST /Exams/Unpublish/{open}")]
    [InlineData("GET /Exams/Paper/{draft}")]
    [InlineData("GET /Results?examId={live}")]
    [InlineData("GET /Results/ExportCsv?examId={live}")]
    [InlineData("GET /Results/Attempt/{attempt}")]
    [InlineData("POST /Results/GradeShortAnswer")]
    [InlineData("POST /Results/ReleaseResults {live}")]
    [InlineData("POST /Results/UnreleaseResults {open}")]
    [InlineData("GET /Questions?examId={draft}")]
    [InlineData("GET /Questions/Create?examId={draft}")]
    [InlineData("POST /Questions/Create")]
    [InlineData("GET /Questions/Edit/{question}")]
    [InlineData("POST /Questions/Edit/{question}")]
    [InlineData("POST /Questions/Delete/{question}")]
    [InlineData("POST /Questions/GenerateAnswerSheet")]
    [InlineData("GET /Enrollment/Manage/{draft}")]
    [InlineData("POST /Enrollment/Save")]
    [InlineData("POST /Enrollment/UploadCsv")]
    [InlineData("GET /Monitor/Live/{live}")]
    [InlineData("GET /Monitor/Feed/{live}")]
    [InlineData("GET /Monitor/Messages?attemptId={attempt}")]
    [InlineData("POST /Monitor/SendMessage")]
    public async Task A3_ExamOwnership_OtherTeacherIsRefused_AndDataIsUnchanged(string request)
    {
        var s = await OwnershipScenario.CreateAsync(app);
        using var teacherB = await Browser.LoggedInAsync(app, s.TeacherB);
        var before = await DbState.OfExamsAsync(app, s.AllExamIds);

        var response = await SendAsync(teacherB, Build(request, s));

        HttpAssert.Status(HttpStatusCode.NotFound, response, $"teacher B: {request}");
        Assert.Equal(before, await DbState.OfExamsAsync(app, s.AllExamIds));
    }

    // Control for the test above: the same pages DO open for the owner, so the 404s above
    // come from the ownership check and not from a wrong id or URL.
    [Theory]
    [InlineData("GET /Exams/Edit/{draft}")]
    [InlineData("GET /Exams/Delete/{draft}")]
    [InlineData("GET /Results?examId={live}")]
    [InlineData("GET /Results/ExportCsv?examId={live}")]
    [InlineData("GET /Results/Attempt/{attempt}")]
    [InlineData("GET /Questions?examId={draft}")]
    [InlineData("GET /Questions/Create?examId={draft}")]
    [InlineData("GET /Questions/Edit/{question}")]
    [InlineData("GET /Enrollment/Manage/{draft}")]
    [InlineData("GET /Monitor/Live/{live}")]
    [InlineData("GET /Monitor/Feed/{live}")]
    public async Task A3_Control_OwnerTeacher_CanOpenTheSamePages(string request)
    {
        var s = await OwnershipScenario.CreateAsync(app);
        using var teacherA = await Browser.LoggedInAsync(app, s.TeacherA);

        HttpAssert.Status(HttpStatusCode.OK, await SendAsync(teacherA, Build(request, s)), $"teacher A: {request}");
    }

    [Fact]
    public async Task A3_Control_OwnerTeacher_PaperRedirectsToShortLivedLink()
    {
        var s = await OwnershipScenario.CreateAsync(app);
        using var teacherA = await Browser.LoggedInAsync(app, s.TeacherA);

        var response = await teacherA.GetAsync($"/Exams/Paper/{s.Draft.Id}");

        HttpAssert.Status(HttpStatusCode.Redirect, response, "teacher A: GET /Exams/Paper");
        Assert.StartsWith("https://blob.invalid/papers/", response.Headers.Location!.ToString());
    }
}
