# Handoff log

Newest entry on top. Add an entry at the end of every work session.

## 2026-10-12 (Claude Code, T01: remove hard-coded seed passwords)
**Done:** `DbSeeder` no longer contains passwords. Roles are still seeded on every startup. Demo accounts are opt-in through `Seed:DemoAccounts:Enabled` plus `Seed:DemoAccounts:AdminPassword` / `TeacherPassword` / `StudentPassword` (user-secrets locally, App Service settings on Azure). The default is off. A missing or rejected password logs a warning naming the account and skips it; startup no longer throws. The decision logic is in `Services/DemoAccountSeedPlanner.cs` (no database) and covered by `DemoAccountSeedPlannerTests`. CI now runs `dotnet test`. README has a "Run locally" section.
**In progress:** PR on branch `fix/remove-hardcoded-seed-passwords`, waiting for review. Not merged, not deployed.
**Next:** Owner rotates the passwords of the demo accounts that already exist on the live database (this change does not touch existing users). The old passwords are still in git history, so treat them as public.
**Gotchas:** `ExamSystem.Tests` is not in `ExamSystem.sln`, so `dotnet test src/ExamSystem.sln` runs nothing; CI points at the test project directly. Seeded demo users get no `StudentProfile` row (unchanged behaviour).
**Decisions:** An unparseable flag (for example "yes") counts as off and logs a warning. Existing users are never modified. No schema change and no migration (`dotnet ef migrations has-pending-model-changes` reports none).

## 2026-09-24 (Sammie)
**Done:** Repo created on GitHub, ASP.NET Core MVC scaffold (.NET 10, Identity, LocalDB) pushed to main, CI workflow and templates added
**In progress:** Nothing
**Next:** Create the Kanban board and first cards, write docs/PROJECT_BRIEF.md
**Gotchas:** Work on feature branches only, never commit directly to main. Run `pwd` before any git command.
**Decisions:** .NET 10 (matches installed SDK); repo is private
