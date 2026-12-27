using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace OCPP.Core.Database
{
    /// <summary>
    /// Database access at the start of the applications.
    /// The database may not be available yet, e.g. after a reboot the SQL Server on the same machine needs longer to start
    /// than the application => wait for it instead of failing the start.
    /// </summary>
    public static class DatabaseStartup
    {
        /// <summary>
        /// Setting with the max. seconds to wait for the database at the start (0 = don't wait)
        /// </summary>
        public const string StartupTimeoutSetting = "DbStartupTimeout";

        /// <summary>
        /// Default for <see cref="StartupTimeoutSetting"/>. Below the start limit of IIS (startupTimeLimit, default 120 seconds).
        /// </summary>
        public const int DefaultStartupTimeoutSeconds = 90;

        /// <summary>
        /// Seconds between two attempts
        /// </summary>
        public static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Waits until the database is available and migrates it (if <paramref name="migrate"/> is set).
        /// Every attempt uses a new DbContext. If the database is still not available after the timeout:
        /// with migration the last error is thrown (the application cannot run with an old schema),
        /// without migration an error is logged and the start continues (as before).
        /// </summary>
        public static async Task PrepareDatabaseAsync(IServiceScopeFactory scopeFactory, bool migrate, TimeSpan timeout, ILogger logger,
            TimeSpan? retryDelay = null, CancellationToken cancellationToken = default)
        {
            try
            {
                await RetryAsync(async () =>
                {
                    using IServiceScope scope = scopeFactory.CreateScope();
                    OCPPCoreContext dbContext = scope.ServiceProvider.GetRequiredService<OCPPCoreContext>();
                    if (migrate)
                    {
                        await dbContext.EnsureMigratedAsync(logger);
                    }
                    else
                    {
                        // only check the connection
                        await dbContext.Database.OpenConnectionAsync(cancellationToken);
                        await dbContext.Database.CloseConnectionAsync();
                    }
                }, timeout, retryDelay ?? DefaultRetryDelay, logger, cancellationToken);
            }
            catch (Exception exp) when (!migrate && !cancellationToken.IsCancellationRequested)
            {
                logger?.LogError(exp, "Database => not available: {0}", exp.Message);
            }
        }

        /// <summary>
        /// Executes the action until it succeeds. Retries after an error as long as the timeout is not reached,
        /// then the last error is thrown. Timeout 0 = only one attempt.
        /// </summary>
        public static async Task RetryAsync(Func<Task> action, TimeSpan timeout, TimeSpan retryDelay, ILogger logger,
            CancellationToken cancellationToken = default)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    await action();
                    if (attempt > 1)
                    {
                        logger?.LogInformation("Database => available after {0} attempts ({1:0} seconds)", attempt, stopwatch.Elapsed.TotalSeconds);
                    }
                    return;
                }
                catch (Exception exp) when (stopwatch.Elapsed + retryDelay < timeout && !cancellationToken.IsCancellationRequested)
                {
                    logger?.LogWarning("Database => not available (attempt {0}, waiting max. {1:0} seconds): {2}",
                        attempt, timeout.TotalSeconds, exp.Message);
                }
                await Task.Delay(retryDelay, cancellationToken);
            }
        }
    }
}
