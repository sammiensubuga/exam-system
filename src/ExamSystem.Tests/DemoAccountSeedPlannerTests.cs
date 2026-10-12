using ExamSystem.Web.Services;

using Xunit;

namespace ExamSystem.Tests;

public class DemoAccountSeedPlannerTests
{
    private const string AdminKey = "Seed:DemoAccounts:AdminPassword";
    private const string TeacherKey = "Seed:DemoAccounts:TeacherPassword";
    private const string StudentKey = "Seed:DemoAccounts:StudentPassword";

    // Generated per run so no password-like value is ever committed, even in tests.
    private static readonly string AdminValue = Guid.NewGuid().ToString();
    private static readonly string TeacherValue = Guid.NewGuid().ToString();
    private static readonly string StudentValue = Guid.NewGuid().ToString();

    private static Func<string, string?> Settings(Dictionary<string, string?> values) =>
        key => values.TryGetValue(key, out var value) ? value : null;

    private static Dictionary<string, string?> EnabledWithAllPasswords() => new()
    {
        [DemoAccountSeedPlanner.EnabledKey] = "true",
        [AdminKey] = AdminValue,
        [TeacherKey] = TeacherValue,
        [StudentKey] = StudentValue,
    };

    [Fact]
    public void NoConfigurationAtAll_SeedsNothing()
    {
        var plan = DemoAccountSeedPlanner.Plan(_ => null);

        Assert.False(plan.Enabled);
        Assert.Empty(plan.ToCreate);
        Assert.Empty(plan.Skipped);
        Assert.Null(plan.FlagWarning);
    }

    [Fact]
    public void PasswordsSetButFlagMissing_SeedsNothing()
    {
        // Default is OFF: passwords alone must not turn seeding on.
        var values = EnabledWithAllPasswords();
        values.Remove(DemoAccountSeedPlanner.EnabledKey);

        var plan = DemoAccountSeedPlanner.Plan(Settings(values));

        Assert.False(plan.Enabled);
        Assert.Empty(plan.ToCreate);
    }

    [Theory]
    [InlineData("false")]
    [InlineData("False")]
    [InlineData("")]
    [InlineData("   ")]
    public void FlagOffOrBlank_SeedsNothingWithoutWarning(string flag)
    {
        var values = EnabledWithAllPasswords();
        values[DemoAccountSeedPlanner.EnabledKey] = flag;

        var plan = DemoAccountSeedPlanner.Plan(Settings(values));

        Assert.False(plan.Enabled);
        Assert.Empty(plan.ToCreate);
        Assert.Null(plan.FlagWarning);
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("1")]
    [InlineData("on")]
    public void FlagUnparseable_SeedsNothingAndWarns(string flag)
    {
        var values = EnabledWithAllPasswords();
        values[DemoAccountSeedPlanner.EnabledKey] = flag;

        var plan = DemoAccountSeedPlanner.Plan(Settings(values));

        Assert.False(plan.Enabled);
        Assert.Empty(plan.ToCreate);
        Assert.NotNull(plan.FlagWarning);
        Assert.Contains(DemoAccountSeedPlanner.EnabledKey, plan.FlagWarning);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    [InlineData(" TRUE ")]
    public void FlagOnWithAllPasswords_SeedsAllThreeWithTheRightRoles(string flag)
    {
        var values = EnabledWithAllPasswords();
        values[DemoAccountSeedPlanner.EnabledKey] = flag;

        var plan = DemoAccountSeedPlanner.Plan(Settings(values));

        Assert.True(plan.Enabled);
        Assert.Empty(plan.Skipped);
        Assert.Collection(plan.ToCreate,
            a => Assert.Equal(new DemoAccount("admin@examsystem.local", "Admin", AdminValue), a),
            a => Assert.Equal(new DemoAccount("teacher@examsystem.local", "Teacher", TeacherValue), a),
            a => Assert.Equal(new DemoAccount("student@examsystem.local", "Student", StudentValue), a));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void FlagOnButOnePasswordMissing_SkipsOnlyThatAccount(string? teacherPassword)
    {
        var values = EnabledWithAllPasswords();
        values[TeacherKey] = teacherPassword;

        var plan = DemoAccountSeedPlanner.Plan(Settings(values));

        Assert.True(plan.Enabled);
        Assert.Equal(["admin@examsystem.local", "student@examsystem.local"], plan.ToCreate.Select(a => a.Email));

        var skipped = Assert.Single(plan.Skipped);
        Assert.Equal("teacher@examsystem.local", skipped.Email);
        Assert.Equal("Teacher", skipped.Role);
        Assert.Contains(TeacherKey, skipped.Reason);
    }

    [Fact]
    public void FlagOnButNoPasswords_SkipsAllThree()
    {
        var plan = DemoAccountSeedPlanner.Plan(Settings(new() { [DemoAccountSeedPlanner.EnabledKey] = "true" }));

        Assert.True(plan.Enabled);
        Assert.Empty(plan.ToCreate);
        Assert.Equal(["Admin", "Teacher", "Student"], plan.Skipped.Select(s => s.Role));
    }

    [Fact]
    public void DemoAccountToString_DoesNotIncludeThePassword()
    {
        var account = new DemoAccount("admin@examsystem.local", "Admin", AdminValue);

        Assert.DoesNotContain(AdminValue, account.ToString());
        Assert.Contains("admin@examsystem.local", account.ToString());
    }

    [Fact]
    public void SkipReasons_NeverContainAPasswordValue()
    {
        // Admin and Student are set, Teacher is missing: the reasons that get logged
        // must not leak the values that were configured for the other accounts.
        var values = EnabledWithAllPasswords();
        values.Remove(TeacherKey);

        var plan = DemoAccountSeedPlanner.Plan(Settings(values));

        foreach (var skipped in plan.Skipped)
        {
            Assert.DoesNotContain(AdminValue, skipped.Reason);
            Assert.DoesNotContain(StudentValue, skipped.Reason);
        }
    }
}
