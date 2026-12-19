using Hangfire;
using ParkingTracker.Backend.Application.Features.Availability.Commands.CleanUpCounts;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.RefreshJobs.Features.Cleanup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "cleanup:availability" (ADR-0045 section 5): every hour it deletes the spot availability counters older than
///              24 hours and the daily totals older than 30 days, so a stored count never outlives its retention. It never retries: the next
///              hour is the retry. It touches no account table, and its log line holds only how many rows were deleted.
/// </summary>
[AutomaticRetry(Attempts = 0)]
public sealed partial class AvailabilityCleanupJob
{
	#region Constants
	/// <summary>
	/// The identifier of the recurring job.
	/// </summary>
	public const string RecurringJobId = "cleanup:availability";
	#endregion

	#region Fields
	/// <summary>
	/// Sends the command.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<AvailabilityCleanupJob> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityCleanupJob"/> class.
	/// </summary>
	/// <param name="sender">Sends the command.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AvailabilityCleanupJob(ISender sender, ILogger<AvailabilityCleanupJob> logger)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(logger);
		this.sender = sender;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Deletes what is past its retention and logs how much.
	/// </summary>
	/// <param name="cancellationToken">Cancels the deletion.</param>
	/// <returns>A task that completes when the rows are deleted.</returns>
	/// <exception cref="InvalidOperationException">The clean-up failed.</exception>
	public async Task RunAsync(CancellationToken cancellationToken)
	{
		var result = await sender.Send(new CleanUpAvailabilityCountsCommand(), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			throw new InvalidOperationException($"The availability clean-up failed: {result.Error.Code}");
		}

		LogDone(result.Value.Counters, result.Value.Totals);
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs the end of the clean-up.
	/// </summary>
	/// <param name="counters">The counter rows deleted.</param>
	/// <param name="totals">The daily total rows deleted.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Availability clean-up done: {Counters} counter rows and {Totals} daily totals deleted")]
	private partial void LogDone(int counters, int totals);
	#endregion
}
