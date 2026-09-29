using ExamSystem.Web.Models;
using ExamSystem.Web.Services;

using Xunit;

namespace ExamSystem.Tests;

public class SeverityServiceTests
{
    [Theory]
    [InlineData(ProctorEventType.NoFace, 10)]
    [InlineData(ProctorEventType.MultipleFaces, 20)]
    [InlineData(ProctorEventType.TabSwitch, 15)]
    [InlineData(ProctorEventType.FullscreenExit, 15)]
    [InlineData(ProctorEventType.CopyPaste, 10)]
    [InlineData(ProctorEventType.MissedHeartbeat, 5)]
    public void PointsFor_ReturnsTheDefinedWeightForEachEventType(ProctorEventType type, int expectedPoints)
    {
        Assert.Equal(expectedPoints, SeverityService.PointsFor(type));
    }

    [Fact]
    public void RunningTotal_AddsTheNewEventsPointsToTheExistingScore()
    {
        var result = SeverityService.RunningTotal(currentSeverityScore: 30, newEvent: ProctorEventType.TabSwitch);

        Assert.Equal(45, result); // 30 + 15
    }

    [Fact]
    public void RunningTotal_FromZero_EqualsJustThatOneEventsPoints()
    {
        var result = SeverityService.RunningTotal(currentSeverityScore: 0, newEvent: ProctorEventType.NoFace);

        Assert.Equal(10, result);
    }

    [Fact]
    public void ShouldAutoSubmit_IsFalseWhileBelowThreshold()
    {
        Assert.False(SeverityService.ShouldAutoSubmit(severityScore: 99, threshold: 100));
    }

    [Fact]
    public void ShouldAutoSubmit_IsTrueExactlyAtTheThreshold()
    {
        // At, not just over: a student should not need to exceed the threshold to trigger it.
        Assert.True(SeverityService.ShouldAutoSubmit(severityScore: 100, threshold: 100));
    }

    [Fact]
    public void ShouldAutoSubmit_IsTrueWellPastTheThreshold()
    {
        Assert.True(SeverityService.ShouldAutoSubmit(severityScore: 250, threshold: 100));
    }

    [Fact]
    public void SequenceOfEvents_AccumulatesAndEventuallyCrossesThreshold()
    {
        // Simulates what the controller will do in step 10: fold events into a running
        // total one at a time, exactly as they'd arrive over the course of a real attempt.
        var threshold = 40;
        var score = 0;
        var crossedAt = -1;

        var events = new[]
        {
            ProctorEventType.MissedHeartbeat, // 5  -> 5
            ProctorEventType.NoFace,          // 10 -> 15
            ProctorEventType.TabSwitch,       // 15 -> 30
            ProctorEventType.NoFace,          // 10 -> 40, crosses here
            ProctorEventType.NoFace           // 10 -> 50, still over, but already crossed
        };

        for (var i = 0; i < events.Length; i++)
        {
            score = SeverityService.RunningTotal(score, events[i]);
            if (crossedAt == -1 && SeverityService.ShouldAutoSubmit(score, threshold))
            {
                crossedAt = i;
            }
        }

        Assert.Equal(50, score);
        Assert.Equal(3, crossedAt); // the fourth event (index 3) is what tips it over
    }
}