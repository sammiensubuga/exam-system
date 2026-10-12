using System.Collections.Concurrent;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using ExamSystem.Web.Data;
using ExamSystem.Web.Services;

namespace ExamSystem.IntegrationTests.Infrastructure;

// The real app (Program.cs, real middleware, real controllers and views, real Identity)
// running in memory against a real SQL Server database that belongs to one test class.
//
// Lifecycle, per test class (xUnit IClassFixture):
//   1. InitializeAsync creates a uniquely named database and applies every EF migration to it.
//      This must happen before the host starts, because Program.cs seeds roles on startup
//      and does not migrate. The migrating context is created exactly as `dotnet ef database
//      update` creates it (EF's DbContextActivator runs Program.cs only up to Build()), so it has
//      the app's real model, including what AddDefaultIdentity configures for Identity's tables.
//   2. The host starts in the "Testing" environment, with demo-account seeding off and
//      IBlobStorageService replaced by InMemoryBlobStorage.
//   3. DisposeAsync stops the host and drops the database.
public class ExamAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private string _connectionString = string.Empty;
    private readonly ConcurrentBag<IServiceScope> _scopes = new();

    public InMemoryBlobStorage Blobs { get; } = new();

    public string DatabaseName { get; } = $"OesTest_{Guid.NewGuid():N}";

    public virtual async Task InitializeAsync()
    {
        var server = await TestSqlServer.GetServerConnectionStringAsync();
        _connectionString = new SqlConnectionStringBuilder(server)
        {
            InitialCatalog = DatabaseName,
            MultipleActiveResultSets = true,
            TrustServerCertificate = true
        }.ConnectionString;

        await using (var db = (ApplicationDbContext)DbContextActivator.CreateInstance(
            typeof(ApplicationDbContext), typeof(Program).Assembly, reportHandler: null, args: HostArguments()))
        {
            await db.Database.MigrateAsync();
        }

        // Touching Services starts the host, so a startup failure (for example seeding)
        // fails here with the real exception instead of inside the first test.
        _ = Services;
    }

    public new async Task DisposeAsync()
    {
        foreach (var scope in _scopes)
        {
            scope.Dispose();
        }

        await base.DisposeAsync();

        // Only dropping the database, so a plain context is enough here.
        await using var db = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(_connectionString).Options);
        await db.Database.EnsureDeletedAsync();
    }

    // A fresh context from the app's own container (same model, same database) for test
    // setup and for checking what the app wrote.
    public ApplicationDbContext CreateDbContext()
    {
        var scope = Services.CreateScope();
        _scopes.Add(scope);
        return scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    }

    // Same settings as ConfigureWebHost, in command-line form for DbContextActivator.
    private string[] HostArguments() =>
    [
        "--environment=Testing",
        $"--ConnectionStrings:DefaultConnection={_connectionString}",
        $"--{DemoAccountSeedPlanner.EnabledKey}=false"
    ];

    public TestData Data => new(this);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // UseSetting, not ConfigureAppConfiguration: Program.cs reads the connection string
        // before Build(), and host settings are the ones visible that early.
        builder.UseSetting("ConnectionStrings:DefaultConnection", _connectionString);
        builder.UseSetting(DemoAccountSeedPlanner.EnabledKey, "false");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IBlobStorageService>();
            services.AddSingleton<IBlobStorageService>(Blobs);
        });
    }

    public HttpClient CreateBrowserClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    public UserManager<IdentityUser> UserManager(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
}
