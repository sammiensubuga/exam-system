# Project Brief: Online Examination System with AI Proctoring

Final year project. Paste this file at the start of every AI session and read it before writing code.

## Stack
- ASP.NET Core MVC on .NET 10, C#, Razor views, Bootstrap (template default)
- ASP.NET Core Identity for auth (do not hand-roll authentication)
- Entity Framework Core with SQL Server LocalDB
- face-api.js for client-side face detection (model files served locally, not from a CDN)
- xUnit for tests (project: ExamSystem.Tests, added later)
- Git and GitHub, CI on every PR (.github/workflows/ci.yml)

## Roles
Admin, Teacher, Student. Every controller action needs an [Authorize] rule. Also check ownership: a teacher sees only their own exams, a student sees only their own attempts.

## Scope
**Must have**
- Auth with the three roles
- Exam and question CRUD (MCQ, True/False, Short Answer)
- Timed exam taking with autosave, server-side timer, auto-submit on timeout
- Auto-grading for MCQ and True/False; results view
- Proctoring events: tab switch, fullscreen exit, copy/paste, no face, multiple faces
- Severity score with configurable threshold, auto-submit, snapshots on flagged events
- Teacher proctoring report (event log and snapshots per student)

**Should have**
- Manual grading screen for Short Answer
- Teacher override or reinstate after a proctor auto-submit
- Randomised question and option order

**Stretch (cut first, in this order)**
1. SignalR live monitoring
2. Report polish
3. Short Answer nuance

## Non-negotiable rules
1. The server is the source of truth for the exam timer, the score, and auto-submit. The browser only reports events.
2. Never send correct answers to the browser before results are released (check page source and API responses).
3. Proctor auto-submit must be reversible by the teacher. Mark it "auto-submitted by proctor".
4. Show a consent screen before proctoring starts. Store snapshots as files on disk with the path in the database, never as base64 in SQL.
5. Detect face absence only after a few continuous seconds, and check about every 1-2 seconds, to avoid false positives.
6. Autosave answers periodically so a dropped connection or power cut does not lose the exam.
7. No passwords, keys, or real credentials in the repo. Use dotnet user-secrets.
8. Put pure logic (grading, severity scoring) in Services/ with no database dependency, so it can be unit tested.

## Folder conventions
- src/ExamSystem.Web: the web app (Controllers, Views, Models, Data, Services, Areas)
- Organise by module using Areas as they appear (for example Exams, Proctoring, Reports)
- docs/: requirements, design (ERD, use cases, sequence diagrams), testing, report, presentation, HANDOFF.md

## Git workflow
- Never commit directly to main. Branches: feature/..., fix/..., docs/..., chore/...
- Commit messages: feat: add exam timer countdown (not "fix stuff")
- Open a PR for every change and wait for CI to pass before merging
- Migrations: whoever changes the model creates the migration. Pull first, never edit an applied migration, keep only one branch with schema changes open at a time, and note pending schema changes in HANDOFF.md
- End every session with a HANDOFF.md entry and everything pushed

## Common commands
dotnet build src\ExamSystem.sln
dotnet run --project src\ExamSystem.Web --launch-profile http
dotnet tool install --global dotnet-ef
dotnet ef database update --project src\ExamSystem.Web
dotnet ef migrations add MigrationName --project src\ExamSystem.Web

## Definition of done
Works against its acceptance criteria, tested manually, no new build warnings or console errors, CI green, merged via PR, docs and HANDOFF.md updated.

## Demo environment
Run on localhost. The webcam needs a secure context (HTTPS or localhost).
