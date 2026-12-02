namespace ParkingTracker.RefreshJobs.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of the jobs host, bound from the section <see cref="SectionName"/> (ADR-0013, ADR-0035): the name its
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
	/// Gets or sets the maximum size of the pool Hangfire keeps on the database.
	/// </summary>
	public int HangfirePoolSize { get; set; } = 5;

	/// <summary>
	/// Gets or sets the settings of the outbox drain.
	/// </summary>
	public OutboxDrainSettings Outbox { get; set; } = new();
	#endregion

	#region Nested Types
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
