using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.RefreshJobs.Features.Hosting;

namespace ParkingTracker.RefreshJobs.Features.Heartbeat;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "heartbeat" (ADR-0035): every few minutes, in Europe/Brussels time, it checks that the host can
///              reach the parking database through Entity Framework. A run that succeeds proves that the scheduler fires, a worker
///              executes and the role of the host can connect; Hangfire records the last run in its storage, where the deploy gate
///              and the status command read it. It is never retried: the next run is the retry.
/// </summary>
[AutomaticRetry(Attempts = 0)]
public sealed partial class HeartbeatJob
{
	#region Constants
	/// <summary>
	/// The identifier of the recurring job.
	/// </summary>
	public const string RecurringJobId = "heartbeat";
	#endregion

	#region Fields
	/// <summary>
	/// The database context.
	/// </summary>
	private readonly ParkingDataDbContext database;

	/// <summary>
	/// The settings of the host.
	/// </summary>
	private readonly IOptions<RefreshJobsOptions> options;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<HeartbeatJob> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="HeartbeatJob"/> class.
	/// </summary>
	/// <param name="database">The database context.</param>
	/// <param name="options">The settings of the host.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public HeartbeatJob(ParkingDataDbContext database, IOptions<RefreshJobsOptions> options, TimeProvider clock, ILogger<HeartbeatJob> logger)
	{
		ArgumentNullException.ThrowIfNull(database);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.database = database;
		this.options = options;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Checks the database connection and logs the beat.
	/// </summary>
	/// <param name="cancellationToken">Cancels the check.</param>
	/// <returns>A task that completes when the beat is logged.</returns>
	/// <exception cref="InvalidOperationException">The host cannot reach the parking database.</exception>
	public async Task RunAsync(CancellationToken cancellationToken)
	{
		if (!await database.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false))
		{
			throw new InvalidOperationException("The jobs host cannot reach the parking database.");
		}

		var serverName = options.Value.ServerName;
		var now = clock.GetUtcNow();
		LogHeartbeat(serverName, now);
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a successful beat.
	/// </summary>
	/// <param name="serverName">The name of the Hangfire server.</param>
	/// <param name="now">The moment of the beat.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Heartbeat of {ServerName} at {Now}")]
	private partial void LogHeartbeat(string serverName, DateTimeOffset now);
	#endregion
}
