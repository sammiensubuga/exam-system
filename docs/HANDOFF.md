# Handoff log

Newest entry on top. Add an entry at the end of every work session.

## 2026-10-12 (Claude Code, integration test suite)
**Done:** Added `src/ExamSystem.IntegrationTests`. It runs the real app in memory (WebApplicationFactory) against a real, throwaway SQL Server (Testcontainers by default, or `OES_TEST_SQL_CONNECTION`) and checks access control, exam and attempt ownership, anti-forgery, and brief rules 1–4 and 7 through real HTTP requests. Added `AttemptClockTests` to the unit tests. Both test projects are now in `ExamSystem.sln`, and CI runs `dotnet test src/ExamSystem.sln`. Added the README "Tests" section and `docs/TEST_PLAN.md`. No production code changed: .NET 10 already makes `Program` public, so `public partial class Program { }` was not needed.
**In progress:** Stacked PR from `test/integration-suite` into `fix/remove-hardcoded-seed-passwords` (PR 22 was not merged yet). When PR 22 merges, retarget this PR to `main`.
**Next:** Enable each skipped test in the task that fixes it: F2/F3 in T02, F6 in T04, F7 in T05, F8 in T06. New finding N1 (an overlong review note causes HTTP 500) needs a task.
**Gotchas:** Integration tests need Docker or `OES_TEST_SQL_CONNECTION`; with neither, they fail on purpose. The test database is migrated through EF's `DbContextActivator` (the same path as `dotnet ef database update`), because a plain `DbContext` misses the Identity settings that `AddDefaultIdentity` applies and reports pending model changes. F8 today returns 200 and records an unknown event type as a 15-point TabSwitch, not a 500. When adding a migration, nothing in the tests needs to change.
**Decisions:** Each test class gets its own database; the ownership tests also build fresh data per test, so one request cannot hide another's failure. Correct-answer secrecy on the Take page is checked by requiring identical markup for correct and wrong options. No schema change, no migration.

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
