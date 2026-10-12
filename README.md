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

### Test
```
dotnet test src/ExamSystem.Tests
```
