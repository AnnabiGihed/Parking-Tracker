using Hangfire;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Commands.DeleteExpired;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.RefreshJobs.Features.Cleanup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "cleanup:occupied-spaces" (ADR-0054): every hour it deletes the occupied spaces that had
///              no news for 72 hours. A read already leaves them out; this removes them from the database. It never retries: the next hour is the
///              retry. Its log line holds only how many rows were deleted, never a position.
/// </summary>
[AutomaticRetry(Attempts = 0)]
public sealed partial class OccupiedSpacesCleanupJob
{
	#region Constants
	/// <summary>
	/// The identifier of the recurring job.
	/// </summary>
	public const string RecurringJobId = "cleanup:occupied-spaces";
	#endregion

	#region Fields
	/// <summary>
	/// Sends the command.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<OccupiedSpacesCleanupJob> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpacesCleanupJob"/> class.
	/// </summary>
	/// <param name="sender">Sends the command.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public OccupiedSpacesCleanupJob(ISender sender, ILogger<OccupiedSpacesCleanupJob> logger)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(logger);
		this.sender = sender;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Deletes the spaces that ended and logs how many.
	/// </summary>
	/// <param name="cancellationToken">Cancels the deletion.</param>
	/// <returns>A task that completes when the rows are deleted.</returns>
	/// <exception cref="InvalidOperationException">The clean-up failed.</exception>
	public async Task RunAsync(CancellationToken cancellationToken)
	{
		var result = await sender.Send(new DeleteExpiredOccupiedSpacesCommand(), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			throw new InvalidOperationException($"The clean-up of the occupied spaces failed: {result.Error.Code}");
		}

		LogDone(result.Value);
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs the end of the clean-up.
	/// </summary>
	/// <param name="spaces">The rows deleted.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Occupied spaces clean-up done: {Spaces} rows deleted")]
	private partial void LogDone(int spaces);
	#endregion
}
