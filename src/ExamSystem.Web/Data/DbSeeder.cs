using Microsoft.AspNetCore.Identity;

using ExamSystem.Web.Services;

namespace ExamSystem.Web.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
        var configuration = services.GetRequiredService<IConfiguration>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DbSeeder));

        string[] roles = ["Admin", "Teacher", "Student"];
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        // Demo accounts are opt-in (see README, "Run locally"). Passwords come from
        // configuration only. Log account names and reasons, never password values.
        var plan = DemoAccountSeedPlanner.Plan(key => configuration[key]);

        if (plan.FlagWarning is not null)
        {
            logger.LogWarning("Demo account seeding skipped: {Reason}", plan.FlagWarning);
        }

        if (!plan.Enabled)
        {
            return;
        }

        foreach (var skipped in plan.Skipped)
        {
            logger.LogWarning("Demo account {Email} ({Role}) not seeded: {Reason}.",
                skipped.Email, skipped.Role, skipped.Reason);
        }

        foreach (var account in plan.ToCreate)
        {
            await EnsureDemoUserAsync(userManager, logger, account);
        }
    }

    private static async Task EnsureDemoUserAsync(
        UserManager<IdentityUser> userManager,
        ILogger logger,
        DemoAccount account)
    {
        // Never modify an existing user, including its password.
        var existing = await userManager.FindByEmailAsync(account.Email);
        if (existing is not null)
        {
            return;
        }

        var user = new IdentityUser
        {
            UserName = account.Email,
            Email = account.Email,
            EmailConfirmed = true
        };

        var result = await userManager.CreateAsync(user, account.Password);
        if (!result.Succeeded)
        {
            // Identity's error descriptions name the rule broken, not the password itself.
            logger.LogWarning("Demo account {Email} ({Role}) not seeded: {Errors}",
                account.Email, account.Role, string.Join(" ", result.Errors.Select(e => e.Description)));
            return;
        }

        var roleResult = await userManager.AddToRoleAsync(user, account.Role);
        if (!roleResult.Succeeded)
        {
            logger.LogWarning("Demo account {Email} was created but could not be added to role {Role}: {Errors}",
                account.Email, account.Role, string.Join(" ", roleResult.Errors.Select(e => e.Description)));
            return;
        }

        logger.LogInformation("Demo account {Email} ({Role}) created.", account.Email, account.Role);
    }
}
