using Hangfire;

namespace ParkingTracker.RefreshJobs.Features.Scheduling;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How one recurring job is registered: its identifier and the call that adds or updates it with a cron expression.
/// </summary>
/// <param name="Id">The identifier of the recurring job.</param>
/// <param name="Register">Adds or updates the recurring job with a cron expression and options.</param>
/// <param name="Schedule">Creates a one-off run of the same job, scheduled after a delay, and returns the Hangfire job identifier.</param>
public sealed record RecurringJobRegistration(string Id, Action<IRecurringJobManager, string, RecurringJobOptions> Register, Func<IBackgroundJobClient, TimeSpan, string> Schedule)
{
	#region Public Methods
	/// <summary>
	/// Adds or updates the recurring job.
	/// </summary>
	/// <param name="manager">Registers the recurring job.</param>
	/// <param name="cron">The cron expression.</param>
	/// <param name="options">The options, with the time zone.</param>
	public void AddOrUpdate(IRecurringJobManager manager, string cron, RecurringJobOptions options)
	{
		Register(manager, cron, options);
	}

	/// <summary>
	/// Creates a one-off run of the job that waits in the scheduled state, so the caller can set job parameters before it is enqueued.
	/// </summary>
	/// <param name="client">Creates the Hangfire job.</param>
	/// <param name="delay">How long the job waits; the caller enqueues it earlier.</param>
	/// <returns>The Hangfire job identifier.</returns>
	public string CreateScheduled(IBackgroundJobClient client, TimeSpan delay)
	{
		return Schedule(client, delay);
	}
	#endregion
}
