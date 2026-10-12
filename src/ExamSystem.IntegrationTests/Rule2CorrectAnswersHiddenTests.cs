using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

using AngleSharp.Html.Parser;

using ExamSystem.IntegrationTests.Infrastructure;
using ExamSystem.Web.Models;

namespace ExamSystem.IntegrationTests;

// Brief rule 2: correct answers are never sent to the browser before results are released.
public class Rule2CorrectAnswersHiddenTests(ExamAppFactory app) : IClassFixture<ExamAppFactory>
{
    [Fact]
    public async Task C1_Rule2_TakePage_CorrectAndWrongOptionsHaveIdenticalMarkup()
    {
        var teacher = await app.Data.TeacherAsync();
        var student = await app.Data.StudentAsync();
        var exam = await app.Data.ExamAsync(teacher);
        // The correct option sits at a different position in each question.
        var questions = new[]
        {
            await app.Data.MultipleChoiceAsync(exam, points: 1, order: 1, correctIndex: 0),
            await app.Data.MultipleChoiceAsync(exam, points: 1, order: 2, correctIndex: 2),
            await app.Data.MultipleChoiceAsync(exam, points: 1, order: 3, correctIndex: 3),
            await app.Data.TrueFalseAsync(exam, points: 1, order: 4, answerIsTrue: true),
            await app.Data.TrueFalseAsync(exam, points: 1, order: 5, answerIsTrue: false)
        };
        var attempt = await app.Data.AttemptAsync(exam, student);
        using var browser = await Browser.LoggedInAsync(app, student);

        var html = await browser.GetStringAsync($"/Attempts/Take/{attempt.Id}");

        var document = new HtmlParser().ParseDocument(html);
        foreach (var question in questions)
        {
            var labels = document.QuerySelectorAll($"input[type=radio][data-question-id='{question.Id}']")
                .Select(input => input.Closest("label")!)
                .ToList();
            Assert.Equal(question.Options.Count, labels.Count);

            // Normalise away the only two things that are allowed to differ between options:
            // the option's id and its visible text. Everything left must be byte-for-byte equal,
            // so no class, attribute, data-* value, comment or ordering hint can single out the
            // correct option.
            var normalised = question.Options.Select(option =>
            {
                var label = labels.Single(l => l.QuerySelector("input")!.GetAttribute("value") == option.Id.ToString());
                return label.OuterHtml
                    .Replace($"value=\"{option.Id}\"", "value=\"{id}\"")
                    .Replace($">{option.Text}<", ">{text}<");
            }).Distinct().ToList();

            Assert.True(normalised.Count == 1,
                $"Question {question.Order}: options render differently, which could reveal the correct one:\n" +
                string.Join("\n---\n", normalised));
        }

        // And nothing on the page names correctness at all.
        Assert.DoesNotMatch(new Regex("correct", RegexOptions.IgnoreCase), html);
    }

    [Fact]
    public async Task C2_Rule2_SaveResponse_IsTheSameForRightAndWrongAnswers()
    {
        var teacher = await app.Data.TeacherAsync();
        var student = await app.Data.StudentAsync();
        var exam = await app.Data.ExamAsync(teacher);
        var mcq = await app.Data.MultipleChoiceAsync(exam, points: 4, order: 1, correctIndex: 2);
        var attempt = await app.Data.AttemptAsync(exam, student);
        using var browser = await Browser.LoggedInAsync(app, student);

        async Task<JsonElement> SaveAsync(Option option)
        {
            var response = await browser.PostFormAsync("/Attempts/Save", new Dictionary<string, string?>
            {
                ["attemptId"] = attempt.Id.ToString(),
                ["questionId"] = mcq.Id.ToString(),
                ["selectedOptionId"] = option.Id.ToString()
            });
            HttpAssert.Status(HttpStatusCode.OK, response, "POST /Attempts/Save");
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
        }

        var right = await SaveAsync(mcq.Options.Single(o => o.IsCorrect));
        var wrong = await SaveAsync(mcq.Options.First(o => !o.IsCorrect));

        foreach (var body in new[] { right, wrong })
        {
            Assert.Equal(["saved", "secondsLeft"], body.EnumerateObject().Select(p => p.Name).Order().ToArray());
            Assert.True(body.GetProperty("saved").GetBoolean());
        }
    }

    [Fact]
    public async Task C3_Rule2_ResultPage_IsBlockedBeforeRelease_AndVisibleAfter()
    {
        var teacher = await app.Data.TeacherAsync();
        var student = await app.Data.StudentAsync();
        var exam = await app.Data.ExamAsync(teacher);
        var mcq = await app.Data.MultipleChoiceAsync(exam, points: 4, order: 1, correctIndex: 2);
        var attempt = await app.Data.AttemptAsync(exam, student);
        using var studentBrowser = await Browser.LoggedInAsync(app, student);
        using var teacherBrowser = await Browser.LoggedInAsync(app, teacher);
        await studentBrowser.PostFormAsync("/Attempts/Save", new Dictionary<string, string?>
        {
            ["attemptId"] = attempt.Id.ToString(),
            ["questionId"] = mcq.Id.ToString(),
            ["selectedOptionId"] = mcq.Options.Single(o => o.IsCorrect).Id.ToString()
        });
        await studentBrowser.PostFormAsync("/Attempts/Submit", new Dictionary<string, string?> { ["attemptId"] = attempt.Id.ToString() });

        // Before release: no result page, and the attempts list shows no score.
        HttpAssert.RedirectsTo("/", await studentBrowser.GetAsync($"/Attempts/Result/{attempt.Id}"), "Result before release");
        var listBefore = await studentBrowser.GetStringAsync("/Attempts/Results");
        Assert.DoesNotContain("<strong>4 / 4</strong>", listBefore);

        // The exam's own teacher releases results through the real endpoint.
        HttpAssert.RedirectsTo("/Results", await teacherBrowser.PostFormAsync("/Results/ReleaseResults",
            new Dictionary<string, string?> { ["examId"] = exam.Id.ToString() }), "POST /Results/ReleaseResults");

        var after = await studentBrowser.GetAsync($"/Attempts/Result/{attempt.Id}");
        HttpAssert.Status(HttpStatusCode.OK, after, "Result after release");
        Assert.Contains("<span class=\"dash-stat-value\">4</span>", await after.Content.ReadAsStringAsync());
        Assert.Contains("<strong>4 / 4</strong>", await studentBrowser.GetStringAsync("/Attempts/Results"));
    }
}
