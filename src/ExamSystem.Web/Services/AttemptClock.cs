namespace ExamSystem.Web.Services;

// All exam-timing rules live here and nowhere else. It has no database or HTTP dependency,
// so every rule can be unit tested by passing in explicit times.
public static class AttemptClock
{
    // Saves that arrive just after the deadline still count, so network delay
    // doesn't cost a student an answer they gave in time.
    public static readonly TimeSpan SaveGrace = TimeSpan.FromSeconds(5);

    public static DateTime ComputeDeadline(DateTime startedAt, int durationMinutes) =>
        startedAt.AddMinutes(durationMinutes);

    public static bool IsExpired(DateTime deadlineAt, DateTime now) =>
        now >= deadlineAt;

    public static bool CanAcceptSave(DateTime deadlineAt, DateTime now) =>
        now <= deadlineAt + SaveGrace;

    // Whole seconds left, rounded up so the display shows 1 until time is truly up.
    public static int SecondsRemaining(DateTime deadlineAt, DateTime now) =>
        Math.Max(0, (int)Math.Ceiling((deadlineAt - now).TotalSeconds));
}