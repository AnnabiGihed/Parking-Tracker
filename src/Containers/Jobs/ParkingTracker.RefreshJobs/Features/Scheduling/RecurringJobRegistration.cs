using Hangfire;

namespace ParkingTracker.RefreshJobs.Features.Scheduling;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How one recurring job is registered: its identifier and the call that adds or updates it with a cron expression.
/// </summary>
/// <param name="Id">The identifier of the recurring job.</param>
/// <param name="Register">Adds or updates the recurring job with a cron expression and options.</param>
public sealed record RecurringJobRegistration(string Id, Action<IRecurringJobManager, string, RecurringJobOptions> Register)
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
	#endregion
}
