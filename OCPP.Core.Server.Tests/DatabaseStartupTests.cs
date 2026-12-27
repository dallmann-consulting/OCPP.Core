using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OCPP.Core.Database;

namespace OCPP.Core.Server.Tests
{
    /// <summary>
    /// At the start the database may not be available yet (e.g. SQL Server starts slower after a reboot)
    /// => the applications wait for it instead of failing the start
    /// </summary>
    public class DatabaseStartupTests
    {
        private static readonly TimeSpan ShortDelay = TimeSpan.FromMilliseconds(50);

        [Fact]
        public async Task Retry_SucceedsAfterErrors()
        {
            int calls = 0;
            await DatabaseStartup.RetryAsync(() =>
            {
                calls++;
                if (calls < 3) throw new InvalidOperationException("not available");
                return Task.CompletedTask;
            }, TimeSpan.FromSeconds(10), ShortDelay, NullLogger.Instance, TestContext.Current.CancellationToken);

            Assert.Equal(3, calls);
        }

        [Fact]
        public async Task Retry_AfterTimeout_ThrowsLastError()
        {
            int calls = 0;
            InvalidOperationException exp = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                DatabaseStartup.RetryAsync(() =>
                {
                    calls++;
                    throw new InvalidOperationException("error " + calls);
                }, TimeSpan.FromMilliseconds(300), ShortDelay, NullLogger.Instance, TestContext.Current.CancellationToken));

            Assert.True(calls > 1);
            Assert.Equal("error " + calls, exp.Message);
        }

        [Fact]
        public async Task Retry_TimeoutZero_OnlyOneAttempt()
        {
            int calls = 0;
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                DatabaseStartup.RetryAsync(() =>
                {
                    calls++;
                    throw new InvalidOperationException("not available");
                }, TimeSpan.Zero, ShortDelay, NullLogger.Instance, TestContext.Current.CancellationToken));

            Assert.Equal(1, calls);
        }

        [Fact]
        public async Task Prepare_DatabaseAvailableLater_IsMigrated()
        {
            // the directory of the database file doesn't exist yet => SQLite cannot open the database (like a SQL Server that is still starting)
            string dir = Path.Combine(Path.GetTempPath(), $"ocpp-core-startup-{Guid.NewGuid():N}");
            string connectionString = $"Filename={Path.Combine(dir, "OCPP.Core.sqlite")};";
            try
            {
                using ServiceProvider services = CreateServices(connectionString);
                Task available = Task.Delay(500, TestContext.Current.CancellationToken).ContinueWith(_ => Directory.CreateDirectory(dir));

                await DatabaseStartup.PrepareDatabaseAsync(services.GetRequiredService<IServiceScopeFactory>(), migrate: true,
                    TimeSpan.FromSeconds(20), NullLogger.Instance, ShortDelay, TestContext.Current.CancellationToken);

                await available;
                using IServiceScope scope = services.CreateScope();
                OCPPCoreContext db = scope.ServiceProvider.GetRequiredService<OCPPCoreContext>();
                Assert.Empty(db.Database.GetPendingMigrations());
            }
            finally
            {
                SqliteConnection.ClearPool(new SqliteConnection(connectionString));
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Fact]
        public async Task Prepare_NotAvailable_WithMigration_Throws()
        {
            string connectionString = $"Filename={Path.Combine(Path.GetTempPath(), $"ocpp-core-missing-{Guid.NewGuid():N}", "OCPP.Core.sqlite")};";
            using ServiceProvider services = CreateServices(connectionString);

            await Assert.ThrowsAnyAsync<Exception>(() =>
                DatabaseStartup.PrepareDatabaseAsync(services.GetRequiredService<IServiceScopeFactory>(), migrate: true,
                    TimeSpan.FromMilliseconds(300), NullLogger.Instance, ShortDelay, TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Prepare_NotAvailable_WithoutMigration_ContinuesStart()
        {
            string connectionString = $"Filename={Path.Combine(Path.GetTempPath(), $"ocpp-core-missing-{Guid.NewGuid():N}", "OCPP.Core.sqlite")};";
            using ServiceProvider services = CreateServices(connectionString);

            // no exception: the error is only logged (as before)
            await DatabaseStartup.PrepareDatabaseAsync(services.GetRequiredService<IServiceScopeFactory>(), migrate: false,
                TimeSpan.FromMilliseconds(300), NullLogger.Instance, ShortDelay, TestContext.Current.CancellationToken);
        }

        private static ServiceProvider CreateServices(string connectionString)
        {
            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>() { ["ConnectionStrings:SQLite"] = connectionString })
                .Build();
            ServiceCollection services = new ServiceCollection();
            services.AddOCPPDbContext(configuration);
            return services.BuildServiceProvider();
        }
    }
}
