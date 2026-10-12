using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace ExamSystem.IntegrationTests.Infrastructure;

// Provides one SQL Server for the whole test run. Each test class then creates (and drops)
// its own database on it, see ExamAppFactory.
//
// Default: a throwaway SQL Server container started through Testcontainers (needs Docker).
// Override: set OES_TEST_SQL_CONNECTION to a connection string for a server you already have,
// for example LocalDB on Windows. Its database name is ignored; each test class makes its own.
//
// If neither is available, every integration test FAILS with the message below.
// It never skips or passes silently.
public static class TestSqlServer
{
    public const string OverrideVariable = "OES_TEST_SQL_CONNECTION";

    // Pinned to the same major version as production (SQL Server 2022).
    private const string Image = "mcr.microsoft.com/mssql/server:2022-latest";

    private static readonly Lazy<Task<string>> Server = new(StartAsync, LazyThreadSafetyMode.ExecutionAndPublication);

    private static MsSqlContainer? _container;

    // A connection string to the server with no database chosen. Callers set InitialCatalog.
    public static Task<string> GetServerConnectionStringAsync() => Server.Value;

    private static async Task<string> StartAsync()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(OverrideVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return WithoutDatabase(fromEnvironment);
        }

        try
        {
            _container = new MsSqlBuilder(Image)
                // Generated per run, never stored anywhere.
                .WithPassword($"Aa1!{Guid.NewGuid():N}")
                .Build();

            await _container.StartAsync();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "Integration tests need a SQL Server and none is available. " +
                "Either start Docker (the tests start a throwaway SQL Server container through Testcontainers), " +
                $"or set the {OverrideVariable} environment variable to a SQL Server connection string, " +
                "for example LocalDB on Windows (see README, \"Tests\"). " +
                $"Underlying error: {ex.GetType().Name}: {ex.Message}",
                ex);
        }

        // Ryuk (Testcontainers' reaper) also removes the container if this process dies.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _container.DisposeAsync().AsTask().GetAwaiter().GetResult();

        return WithoutDatabase(_container.GetConnectionString());
    }

    private static string WithoutDatabase(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = string.Empty };
        return builder.ConnectionString;
    }
}
