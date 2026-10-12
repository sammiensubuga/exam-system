# Test plan

This document lists what the automated tests check, which brief rule or known finding each test covers, and what is not tested automatically. It matches the tests in the repository as of 2026-10-12 (branch `test/integration-suite`).

## How the tests run

| Project | What it tests | Needs |
|---|---|---|
| `src/ExamSystem.Tests` | Unit tests of the pure classes in `Services/`: `GradingService`, `SeverityService`, `AttemptClock`, `DemoAccountSeedPlanner`. | Nothing |
| `src/ExamSystem.IntegrationTests` | The real app (`Program.cs`, middleware, controllers, views, Identity) running in memory and called through real HTTP requests, against a real SQL Server database. | Docker, or `OES_TEST_SQL_CONNECTION` (see README, "Tests") |

The integration tests work like this:

- **Database:** each test class gets its own new SQL Server database. All EF migrations are applied to it before the app starts, and it is dropped when the class finishes.
- **Users:** test users are created through Identity's `UserManager` with passwords generated at runtime. Students also get a `StudentProfile` row, as the Register page creates.
- **Settings:** the app runs in a "Testing" environment with demo-account seeding off.
- **File storage:** Azure Blob Storage is replaced by an in-memory fake, so no test contacts Azure or the internet.

CI (`.github/workflows/ci.yml`) runs `dotnet test src/ExamSystem.sln --configuration Release` on every pull request. That runs both projects.

Status key:
- **PASS:** the test exists and passes.
- **SKIPPED (known defect):** the test describes the correct behaviour and is skipped until the task that fixes the defect.
- **NOT COVERED:** no automated test.

## Brief rules

| Rule | What the rule says | Tests | Status |
|---|---|---|---|
| Roles and ownership | Every action needs an `[Authorize]` rule; a teacher sees only their own exams, a student only their own attempts | `A1_Anonymous_IsRedirectedToLogin` (6 pages), `A2_Student_IsDeniedTeacherPages` (6), `A2_Teacher_IsDeniedStudentPages` (3), `A3_ExamOwnership_OtherTeacherIsRefused_AndDataIsUnchanged` (27 requests across Exams, Results, Questions, Enrollment, Monitor), `A3_Control_OwnerTeacher_*` (12), `A4_AttemptOwnership_OtherStudentIsRefused_AndDataIsUnchanged` (9 requests), `A4_Control_OwnerStudent_CanOpenTheSamePages` (4), `A5_AntiForgery_*` (2), `Login_*` (3) | PASS |
| 1 | The server is the source of truth for the timer, the score and auto-submit | `B1_Rule1_DeadlinePassed_ServerClosesAttemptOnNextRequest`, `B2_Rule1_SaveInsideFiveSecondGrace_IsAccepted`, `B2_Rule1_SaveAfterGrace_IsRejected_AndAttemptIsClosed`, `B3_Rule1_Submit_ScoreIsComputedOnServer_AndMatchesGradingService`, `B3_Rule1_SubmitAfterDeadline_IsRecordedAsTimedOut_NotSubmitted`, `B4_Rule1_ProctorAutoSubmit_IsDecidedByServer_WhenSeverityReachesThreshold`; unit tests `AttemptClockTests` (12), `GradingServiceTests` (7), `SeverityServiceTests` (12) | PASS |
| 2 | Correct answers are never sent to the browser before results are released | `C1_Rule2_TakePage_CorrectAndWrongOptionsHaveIdenticalMarkup`, `C2_Rule2_SaveResponse_IsTheSameForRightAndWrongAnswers`, `C3_Rule2_ResultPage_IsBlockedBeforeRelease_AndVisibleAfter` | PASS |
| 3 | A proctor auto-submit can be reversed by the teacher | `D_Rule3_OwnTeacherWithNote_ReversesTermination_AndKeepsTheLog`, `D_Rule3_OwnTeacherWithoutNote_IsRefused` (3 cases), `D_Rule3_OtherTeacher_CannotReverse`, `D_Rule3_Student_CannotReverseOwnTermination`, `D_Rule3_AttemptNotTerminatedByProctor_CannotBeReversed`; `D_Rule3_OwnTeacherWithOverlongNote_IsRefusedCleanly` | PASS, except the overlong-note test: SKIPPED (new finding N1). Not covered: the exact "auto-submitted by proctor" wording shown in the UI. |
| 4 | Consent screen before proctoring; snapshots stored as files with only the path in the database | Storage: `R4_ProctorSnapshot_IsStoredAsFile_AndOnlyItsNameIsInTheDatabase`. Consent: `F6_StartWithoutRecordedConsent_IsRejected` | Storage: PASS. Consent: SKIPPED (known defect F6) |
| 5 | Face absence is reported only after a few continuous seconds, checked every 1–2 seconds | None (this runs in the browser) | NOT COVERED |
| 6 | Answers are autosaved so a dropped connection does not lose the exam | Server side: every saved answer is stored and later graded (`B2_*`, `B3_Rule1_Submit_*`). Browser side: none | Server side: PASS. Browser autosave timing and retry: NOT COVERED |
| 7 | No passwords, keys or credentials in the repository | `E_SeedingOff_AppStarts_ThreeRolesExist_NoDemoUsers`; unit tests `DemoAccountSeedPlannerTests` (18). Test passwords are generated at runtime. | PASS for seeding. There is no automated scan of the repository for secrets: NOT COVERED |
| 8 | Pure logic lives in `Services/` with no database dependency | The unit tests construct these classes directly and run with no database: `GradingServiceTests`, `SeverityServiceTests`, `AttemptClockTests`, `DemoAccountSeedPlannerTests` | PASS |

## Known findings

| Finding | Correct behaviour the test expects | Test | Status | Enable in |
|---|---|---|---|---|
| F2 | Registering with the Teacher role is rejected | `F2_RegisterAsTeacher_IsRejected` | SKIPPED (known defect) | T02 |
| F3 | The account locks after repeated failed logins | `F3_AccountLocksAfterRepeatedFailedLogins` | SKIPPED (known defect) | T02 |
| F6 | `/Attempts/Start` on a proctored exam without recorded consent is rejected | `F6_StartWithoutRecordedConsent_IsRejected` | SKIPPED (known defect) | T04 |
| F7 | `/Identity/Account/Register` returns 404 | `F7_IdentityScaffoldRegisterPage_Returns404` | SKIPPED (known defect) | T05 |
| F8 | A proctor event with an unknown type returns 400 and is not recorded | `F8_ProctorEventWithUnknownType_Returns400` | SKIPPED (known defect) | T06 |

| N1 (new, found by this suite) | A review note over 1000 characters is refused with a message. Today the request fails with HTTP 500 because the database column holds 1000 characters | `D_Rule3_OwnTeacherWithOverlongNote_IsRefusedCleanly` | SKIPPED (new finding) | not yet assigned |

Each of the five F tests was run once with its Skip removed, and each failed against today's code. That confirms the defect exists and that the test detects it. For F8 the current behaviour is not a 500 error: an unknown type such as `999` or `NotARealEventType` is accepted (HTTP 200) and recorded as a `TabSwitch` worth 15 severity points.

## How we know the tests can fail

The tests were checked by temporarily breaking the app in five places, running the suite, and then undoing the change. None of these changes was committed.

| Temporary break | Tests that failed |
|---|---|
| Removed the owner check in `ExamsController` | All 7 `A3_*` rows for `/Exams` |
| Widened the save grace from 5 to 60 seconds | `B2_Rule1_SaveAfterGrace_IsRejected_AndAttemptIsClosed` |
| Gave each option on the Take page a different attribute | `C1_Rule2_TakePage_CorrectAndWrongOptionsHaveIdenticalMarkup` |
| Removed the "results released" check on the student Result page | `C3_Rule2_ResultPage_IsBlockedBeforeRelease_AndVisibleAfter` |
| Removed the review-note check in `ReverseTermination` | `D_Rule3_OwnTeacherWithoutNote_IsRefused` (all 3 cases) |

## Not covered by automated tests

- **Browser behaviour.** Webcam face detection with face-api.js, including the "few continuous seconds" rule (rule 5); tab-switch, fullscreen-exit and copy/paste detection in the browser; the countdown display; the autosave interval and retry after a dropped connection; the consent checkbox. The tests call the same server endpoints the browser calls, but no JavaScript runs.
- **Azure-only behaviour.** Real Blob Storage uploads, short-lived download links and account-key settings; App Service configuration; HTTPS and HSTS in production. The tests use an in-memory file store and plain HTTP.
- **The demo-accounts-on path in a running app.** It is covered by `DemoAccountSeedPlannerTests` and was checked by hand in T01.
- **Wording and layout of pages.** For example the "auto-submitted by proctor" label, Bootstrap styling, and the dashboards.
- **Two students saving the same answer at the same moment** (the duplicate-answer race handled in `AttemptsController.Save`).
- **Exam create and edit with valid input, paper upload validation, CSV enrollment parsing, and restricted-enrollment entry.** These are only tested as "refused for another teacher", not for their own behaviour.
- **Load and performance.**
