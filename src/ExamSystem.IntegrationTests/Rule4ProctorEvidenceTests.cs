using System.Net;

using Microsoft.EntityFrameworkCore;

using ExamSystem.IntegrationTests.Infrastructure;
using ExamSystem.Web.Models;

namespace ExamSystem.IntegrationTests;

// Brief rule 4 (storage half): a snapshot taken on a flagged event is stored as a file, with only
// its name in the database, never the image bytes. The consent half is F6 in KnownDefectTests.
public class Rule4ProctorEvidenceTests(ExamAppFactory app) : IClassFixture<ExamAppFactory>
{
    [Fact]
    public async Task R4_ProctorSnapshot_IsStoredAsFile_AndOnlyItsNameIsInTheDatabase()
    {
        var owner = await app.Data.TeacherAsync();
        var student = await app.Data.StudentAsync();
        var exam = await app.Data.ExamAsync(owner, e => e.ProctoringEnabled = true);
        var attempt = await app.Data.AttemptAsync(exam, student);
        using var studentBrowser = await Browser.LoggedInAsync(app, student);
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0xFF, 0xD9];

        var response = await studentBrowser.PostMultipartAsync("/Attempts/ProctorEvent",
            new Dictionary<string, string> { ["attemptId"] = attempt.Id.ToString(), ["type"] = nameof(ProctorEventType.MultipleFaces) },
            ("snapshot", "snapshot.jpg", jpeg, "image/jpeg"));

        HttpAssert.Status(HttpStatusCode.OK, response, "POST /Attempts/ProctorEvent with a snapshot");
        await using var db = app.CreateDbContext();
        var evt = await db.ProctorEvents.AsNoTracking().SingleAsync(e => e.AttemptId == attempt.Id);
        Assert.Matches("^[0-9a-f]{32}\\.jpg$", evt.SnapshotPath); // a generated file name, not image data
        Assert.Equal(jpeg, app.Blobs.Blobs[("snapshots", evt.SnapshotPath!)].Bytes);

        // The exam's own teacher gets a short-lived link to it; another teacher gets nothing.
        using var ownerBrowser = await Browser.LoggedInAsync(app, owner);
        var link = await ownerBrowser.GetAsync($"/Results/Snapshot/{evt.Id}");
        HttpAssert.Status(HttpStatusCode.Redirect, link, "owner: GET /Results/Snapshot");
        Assert.Equal($"https://blob.invalid/snapshots/{evt.SnapshotPath}", link.Headers.Location!.ToString());

        using var otherBrowser = await Browser.LoggedInAsync(app, await app.Data.TeacherAsync());
        HttpAssert.Status(HttpStatusCode.NotFound, await otherBrowser.GetAsync($"/Results/Snapshot/{evt.Id}"), "other teacher: GET /Results/Snapshot");
    }
}
