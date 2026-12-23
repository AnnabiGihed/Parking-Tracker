namespace ParkingTracker.RefreshJobs.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of the jobs host, bound from the section <see cref="SectionName"/> (ADR-0049, ADR-0035): the name its
///              Hangfire server announces, the number of workers, the schedule of the heartbeat job, the size of the pool Hangfire
///              keeps on the database, and the outbox drain. <see cref="RefreshJobsOptionsValidator"/> checks every value at start-up.
/// </summary>
public sealed class RefreshJobsOptions
{
	#region Constants
	/// <summary>
	/// The name of the configuration section.
	/// </summary>
	public const string SectionName = "RefreshJobs";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the name of the Hangfire server; the deploy gate looks for a heartbeat of the server named after the release.
	/// </summary>
	public string ServerName { get; set; } = "jobs-local";

	/// <summary>
	/// Gets or sets the number of jobs that run at the same time.
	/// </summary>
	public int WorkerCount { get; set; } = 2;

	/// <summary>
	/// Gets or sets the cron expression of the heartbeat job, read in Europe/Brussels time.
	/// </summary>
	public string HeartbeatCron { get; set; } = "*/5 * * * *";

	/// <summary>
	/// Gets or sets how long a refresh run may stay running before the next start of its job abandons it as stuck.
	/// </summary>
	public TimeSpan StuckRunAfter { get; set; } = TimeSpan.FromHours(2);

	/// <summary>
	/// Gets or sets the maximum size of the pool Hangfire keeps on the database.
	/// </summary>
	public int HangfirePoolSize { get; set; } = 5;

	/// <summary>
	/// Gets or sets the cron expression of the cleanup of expired snapshots and runs, read in Europe/Brussels time.
	/// </summary>
	public string CleanupCron { get; set; } = "10 5 * * *";

	/// <summary>
	/// Gets or sets the cron expression of the rebuild of the availability segments, read in Europe/Brussels time; it runs after the last daily refresh of a municipality.
	/// </summary>
	public string AvailabilitySegmentsCron { get; set; } = "40 4 * * *";

	/// <summary>
	/// Gets or sets the cron expression of the hourly clean-up of the availability counters and daily totals, read in Europe/Brussels time.
	/// </summary>
	public string AvailabilityCleanupCron { get; set; } = "25 * * * *";

	/// <summary>
	/// Gets or sets the cron expression of the hourly deletion of the occupied spaces that ended, read in Europe/Brussels time. Their ends are on the whole hour.
	/// </summary>
	public string OccupiedSpacesCleanupCron { get; set; } = "5 * * * *";

	/// <summary>
	/// Gets or sets the settings of the outbox drain.
	/// </summary>
	public OutboxDrainSettings Outbox { get; set; } = new();

	/// <summary>
	/// Gets or sets the settings of the reads of the upstream services.
	/// </summary>
	public UpstreamSettings Upstream { get; set; } = new();

	/// <summary>
	/// Gets or sets the settings of the read of the RDW register of vehicles (ADR-0048).
	/// </summary>
	public RdwSettings Rdw { get; set; } = new();
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The settings of the reads of the upstream services: the page size and the page limit of a layer, the largest answer
	///              read, the requests in flight per host, and the side of a tile in degrees. At 0.30 degrees the region is one tile.
	/// </summary>
	public sealed class UpstreamSettings
	{
		#region Properties
		/// <summary>
		/// Gets or sets the number of features asked for per page of a WFS layer.
		/// </summary>
		public int PageSize { get; set; } = 1000;

		/// <summary>
		/// Gets or sets the most pages read from one layer before the download fails.
		/// </summary>
		public int MaxPages { get; set; } = 50;

		/// <summary>
		/// Gets or sets the largest answer read, in bytes.
		/// </summary>
		public long MaxResponseBytes { get; set; } = 16_777_216;

		/// <summary>
		/// Gets or sets the requests in flight to one host across the process.
		/// </summary>
		public int MaxConcurrentRequestsPerHost { get; set; } = 2;

		/// <summary>
		/// Gets or sets the largest side of a tile, in degrees.
		/// </summary>
		public double TileSpanDegrees { get; set; } = 0.30;
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The settings of the read of the RDW register of vehicles (ADR-0048): the optional application token of the service,
	///              which lifts the shared rate limit of anonymous callers and is a secret that is never logged, and how long the one
	///              aggregate request may take, which is far longer than the other sources because the service counts a whole
	///              register (about 25 seconds in December 2026), and whether the first start queues a run when no models exist.
	/// </summary>
	public sealed class RdwSettings
	{
		#region Properties
		/// <summary>
		/// Gets or sets the application token sent in the <c>X-App-Token</c> header; empty sends none, which the service accepts.
		/// </summary>
		public string AppToken { get; set; } = string.Empty;

		/// <summary>
		/// Gets or sets the limit of time of the request.
		/// </summary>
		public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(120);

		/// <summary>
		/// Gets or sets a value indicating whether the start-up work queues one run of the car models job when the region has
		/// published no car models yet; the monthly schedule would otherwise leave the phone without models until the first of the
		/// month. Tests switch it off so that no start reaches the register.
		/// </summary>
		public bool QueueFirstRun { get; set; } = true;
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The settings of the outbox drain: how often it polls and how many messages it claims at once.
	/// </summary>
	public sealed class OutboxDrainSettings
	{
		#region Properties
		/// <summary>
		/// Gets or sets the time between two polls of the outbox.
		/// </summary>
		public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(5);

		/// <summary>
		/// Gets or sets the number of messages claimed per poll.
		/// </summary>
		public int BatchSize { get; set; } = 20;
		#endregion
	}
	#endregion
}
