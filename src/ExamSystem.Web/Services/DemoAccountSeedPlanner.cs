namespace ExamSystem.Web.Services;

// One demo account the seeder should try to create. The password comes from
// configuration (user-secrets locally, App Service settings on Azure), never from code.
public record DemoAccount(string Email, string Role, string Password)
{
    // The generated record ToString would print the password if this were ever logged.
    public override string ToString() => $"DemoAccount {{ Email = {Email}, Role = {Role} }}";
}

// An account the plan decided not to create, and why. Never carries the password.
public record SkippedDemoAccount(string Email, string Role, string Reason);

public record DemoAccountSeedPlan(
    bool Enabled,
    IReadOnlyList<DemoAccount> ToCreate,
    IReadOnlyList<SkippedDemoAccount> Skipped,
    string? FlagWarning);

// Decides which demo accounts to seed from configuration alone. No database, no Identity:
// whether Identity accepts a password is checked later by the seeder, at create time.
public static class DemoAccountSeedPlanner
{
    public const string EnabledKey = "Seed:DemoAccounts:Enabled";

    private static readonly (string Email, string Role, string PasswordKey)[] Accounts =
    [
        ("admin@examsystem.local", "Admin", "Seed:DemoAccounts:AdminPassword"),
        ("teacher@examsystem.local", "Teacher", "Seed:DemoAccounts:TeacherPassword"),
        ("student@examsystem.local", "Student", "Seed:DemoAccounts:StudentPassword"),
    ];

    // readSetting is a configuration lookup, e.g. key => configuration[key].
    // Default is OFF: a missing, empty or unparseable flag seeds no demo accounts.
    public static DemoAccountSeedPlan Plan(Func<string, string?> readSetting)
    {
        var flag = readSetting(EnabledKey);

        if (string.IsNullOrWhiteSpace(flag))
        {
            return new DemoAccountSeedPlan(false, [], [], null);
        }

        if (!bool.TryParse(flag.Trim(), out var enabled))
        {
            return new DemoAccountSeedPlan(false, [], [],
                $"{EnabledKey} is not 'true' or 'false', so demo accounts are not seeded.");
        }

        if (!enabled)
        {
            return new DemoAccountSeedPlan(false, [], [], null);
        }

        var toCreate = new List<DemoAccount>();
        var skipped = new List<SkippedDemoAccount>();

        foreach (var (email, role, passwordKey) in Accounts)
        {
            var password = readSetting(passwordKey);

            if (string.IsNullOrWhiteSpace(password))
            {
                skipped.Add(new SkippedDemoAccount(email, role, $"{passwordKey} is not set"));
            }
            else
            {
                toCreate.Add(new DemoAccount(email, role, password));
            }
        }

        return new DemoAccountSeedPlan(true, toCreate, skipped, null);
    }
}
