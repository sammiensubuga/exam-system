using ExamSystem.Web.Services;

using Xunit;

namespace ExamSystem.Tests;

public class AttemptClockTests
{
    private static readonly DateTime Deadline = new(2026, 10, 12, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ComputeDeadline_IsStartPlusDurationMinutes()
    {
        var started = new DateTime(2026, 10, 12, 9, 15, 30, DateTimeKind.Utc);

        Assert.Equal(new DateTime(2026, 10, 12, 10, 45, 30, DateTimeKind.Utc), AttemptClock.ComputeDeadline(started, 90));
    }

    [Fact]
    public void IsExpired_IsFalseJustBeforeTheDeadline()
    {
        Assert.False(AttemptClock.IsExpired(Deadline, Deadline.AddTicks(-1)));
    }

    [Fact]
    public void IsExpired_IsTrueExactlyAtTheDeadline()
    {
        Assert.True(AttemptClock.IsExpired(Deadline, Deadline));
    }

    [Fact]
    public void CanAcceptSave_IsTrueExactlyAtTheDeadline()
    {
        Assert.True(AttemptClock.CanAcceptSave(Deadline, Deadline));
    }

    [Fact]
    public void CanAcceptSave_IsTrueInsideTheGrace()
    {
        Assert.True(AttemptClock.CanAcceptSave(Deadline, Deadline.AddSeconds(3)));
    }

    [Fact]
    public void CanAcceptSave_IsTrueAtTheLastMomentOfTheGrace()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), AttemptClock.SaveGrace);
        Assert.True(AttemptClock.CanAcceptSave(Deadline, Deadline + AttemptClock.SaveGrace));
    }

    [Fact]
    public void CanAcceptSave_IsFalseJustAfterTheGrace()
    {
        Assert.False(AttemptClock.CanAcceptSave(Deadline, Deadline + AttemptClock.SaveGrace + TimeSpan.FromTicks(1)));
    }

    [Fact]
    public void SecondsRemaining_RoundsUpPartialSeconds()
    {
        Assert.Equal(2, AttemptClock.SecondsRemaining(Deadline, Deadline.AddSeconds(-1.2)));
        Assert.Equal(1, AttemptClock.SecondsRemaining(Deadline, Deadline.AddMilliseconds(-1)));
    }

    [Fact]
    public void SecondsRemaining_IsZeroAtTheDeadline()
    {
        Assert.Equal(0, AttemptClock.SecondsRemaining(Deadline, Deadline));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(60)]
    [InlineData(86_400)]
    public void SecondsRemaining_IsNeverNegativeAfterTheDeadline(int secondsLate)
    {
        Assert.Equal(0, AttemptClock.SecondsRemaining(Deadline, Deadline.AddSeconds(secondsLate)));
    }
}
