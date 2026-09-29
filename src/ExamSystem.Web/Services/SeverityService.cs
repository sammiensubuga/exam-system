using ExamSystem.Web.Models;

namespace ExamSystem.Web.Services;

public static class SeverityService
{
    // How many points each
    // event type costs. A project-wide table, not per-exam:
    // the exam only controls the threshold at which the total triggers auto-submit.
    private static readonly Dictionary<ProctorEventType, int> Points = new()
    {
        { ProctorEventType.NoFace, 5 },
        { ProctorEventType.MultipleFaces, 20 },
        { ProctorEventType.TabSwitch, 15 },
        { ProctorEventType.FullscreenExit, 15 },
        { ProctorEventType.CopyPaste, 10 },
        { ProctorEventType.MissedHeartbeat, 5 }
    };

    public static int PointsFor(ProctorEventType type) => Points[type];

    // The new running total after adding one event's points to whatever the attempt already had.
    public static int RunningTotal(int currentSeverityScore, ProctorEventType newEvent) =>
        currentSeverityScore + PointsFor(newEvent);

    public static bool ShouldAutoSubmit(int severityScore, int threshold) =>
        severityScore >= threshold;
}