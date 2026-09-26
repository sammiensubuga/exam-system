using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

public enum ProctorEventType
{
    TabSwitch,
    FullscreenExit,
    CopyPaste,
    NoFace,
    MultipleFaces,
    MissedHeartbeat
}

public class ProctorEvent
{
    public int Id { get; set; }

    public int AttemptId { get; set; }
    public Attempt? Attempt { get; set; }

    public ProctorEventType Type { get; set; }

    public DateTime OccurredAt { get; set; }

    public int SeverityPoints { get; set; }

    [MaxLength(1000)]
    public string? Details { get; set; }

    // Path to the snapshot file on disk, e.g. wwwroot/proctor-snapshots/{attemptId}/{guid}.jpg
    // Never store the image bytes here — file path only, per your non-negotiable rule #4.
    public string? SnapshotPath { get; set; }
}