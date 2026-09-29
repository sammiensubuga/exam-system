using ExamSystem.Web.Models;
using ExamSystem.Web.Services;

using Xunit;

namespace ExamSystem.Tests;

public class SeverityServiceTests
{
    [Theory]
    [InlineData(ProctorEventType.NoFace, 5)]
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

        Assert.Equal(5, result);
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
        // Simulates what the controller does: fold events into a running total one at a
        // time, exactly as they'd arrive over the course of a real attempt.
        var threshold = 40;
        var score = 0;
        var crossedAt = -1;

        var events = new[]
        {
            ProctorEventType.MissedHeartbeat, // 5  -> 5
            ProctorEventType.NoFace,          // 5  -> 10
            ProctorEventType.TabSwitch,       // 15 -> 25
            ProctorEventType.NoFace,          // 5  -> 30
            ProctorEventType.TabSwitch        // 15 -> 45, crosses here
        };

        for (var i = 0; i < events.Length; i++)
        {
            score = SeverityService.RunningTotal(score, events[i]);
            if (crossedAt == -1 && SeverityService.ShouldAutoSubmit(score, threshold))
            {
                crossedAt = i;
            }
        }

        Assert.Equal(45, score);
        Assert.Equal(4, crossedAt); // the fifth event (index 4) is what tips it over
    }
}