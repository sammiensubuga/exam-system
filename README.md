# Exam System

## Run locally

### Prerequisites
- .NET 10 SDK
- SQL Server LocalDB (installed with Visual Studio, or on its own from the SQL Server Express installer)
- The EF Core CLI: `dotnet tool install --global dotnet-ef`

### Create the database
From the repository root:

```
dotnet ef database update --project src/ExamSystem.Web
```

### Demo accounts (optional, off by default)
On startup the app always creates the Admin, Teacher and Student roles. It creates the demo
accounts `admin@examsystem.local`, `teacher@examsystem.local` and `student@examsystem.local`
only if you turn them on and give each one a password through `dotnet user-secrets`.
Passwords are never stored in the repository.

```
dotnet user-secrets set "Seed:DemoAccounts:Enabled" "true" --project src/ExamSystem.Web
dotnet user-secrets set "Seed:DemoAccounts:AdminPassword" "<choose-a-password>" --project src/ExamSystem.Web
dotnet user-secrets set "Seed:DemoAccounts:TeacherPassword" "<choose-a-password>" --project src/ExamSystem.Web
dotnet user-secrets set "Seed:DemoAccounts:StudentPassword" "<choose-a-password>" --project src/ExamSystem.Web
```

Each password must meet the Identity rules: at least 6 characters, with an uppercase letter,
a lowercase letter, a digit and a symbol. If a password is missing or rejected, the app still
starts, logs a warning naming that account, and skips it. An account that already exists is
never changed, so changing a secret later does not change that account's password.

### Run
```
dotnet run --project src/ExamSystem.Web --launch-profile http
```

Then open http://localhost:5191.

## Tests

There are two test projects, and both are in `src/ExamSystem.sln`:

- `src/ExamSystem.Tests`: unit tests for the pure logic in `Services/` (grading, severity, timer, seeding plan). No database needed.
- `src/ExamSystem.IntegrationTests`: starts the real app in memory and checks the brief's rules through real HTTP requests against a real, throwaway SQL Server. See `docs/TEST_PLAN.md` for what each test proves.

Run everything (this is what CI runs):

```
dotnet build src/ExamSystem.sln -c Release
dotnet test src/ExamSystem.sln -c Release
```

Run only one project:

```
dotnet test src/ExamSystem.Tests
dotnet test src/ExamSystem.IntegrationTests
```

### Database for the integration tests
By default the integration tests start a SQL Server 2022 container with Testcontainers, so **Docker must be running**. The container and its databases are removed when the run ends. Nothing is sent to Azure.

Without Docker (for example on Windows with LocalDB), point the tests at a SQL Server you already have with the `OES_TEST_SQL_CONNECTION` environment variable. Its database name is ignored: every test class creates its own database named `OesTest_<random>`, applies the migrations, and drops it afterwards.

PowerShell, using LocalDB:

```
$env:OES_TEST_SQL_CONNECTION = "Server=(localdb)\mssqllocaldb;Trusted_Connection=True;TrustServerCertificate=True"
dotnet test src/ExamSystem.IntegrationTests
```

For a server that needs a login, use `User Id=<your-user>;Password=<your-password>` in that string, set only in your own shell. Never commit it.

With neither Docker nor `OES_TEST_SQL_CONNECTION`, every integration test **fails** with a message saying so. They never skip silently.

### Skipped tests
Six integration tests are skipped on purpose. Each one describes the correct behaviour for a defect that is not fixed yet, and its skip reason says which one:

- five known defects, for example "Known defect F2 — enable in T02", which are enabled by the task named in the reason;
- one new finding from this suite, marked "NEW FINDING: ...".

When a fix lands, remove the `Skip` from its test in the same pull request.
