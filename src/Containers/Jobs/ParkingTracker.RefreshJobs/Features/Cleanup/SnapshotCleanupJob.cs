using Hangfire;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.CleanUpExpiredData;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.RefreshJobs.Features.Cleanup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "cleanup:snapshots" (architecture 5.6): deletes the snapshots and runs past their retention. It is
///              never retried: the next day is the retry. It touches no account table, so the jobs role has no right on one; the
///              erasure log is purged on the API side.
/// </summary>
[AutomaticRetry(Attempts = 0)]
public sealed partial class SnapshotCleanupJob
{
	#region Constants
	/// <summary>
	/// The identifier of the recurring job.
	/// </summary>
	public const string RecurringJobId = "cleanup:snapshots";
	#endregion

	#region Fields
	/// <summary>
	/// Sends the command.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<SnapshotCleanupJob> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SnapshotCleanupJob"/> class.
	/// </summary>
	/// <param name="sender">Sends the command.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SnapshotCleanupJob(ISender sender, ILogger<SnapshotCleanupJob> logger)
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
	/// <returns>A task that completes when the data is deleted.</returns>
	/// <exception cref="InvalidOperationException">The cleanup failed.</exception>
	public async Task RunAsync(CancellationToken cancellationToken)
	{
		var result = await sender.Send(new CleanUpExpiredDataCommand(), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			throw new InvalidOperationException($"The cleanup failed: {result.Error.Code}");
		}

		LogDone(result.Value.Superseded, result.Value.Rejected, result.Value.Staged, result.Value.Runs);
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs the end of the cleanup.
	/// </summary>
	/// <param name="superseded">The superseded snapshots deleted.</param>
	/// <param name="rejected">The rejected snapshots deleted.</param>
	/// <param name="staged">The staged snapshots deleted.</param>
	/// <param name="runs">The runs deleted.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Cleanup done: {Superseded} superseded, {Rejected} rejected, {Staged} staged snapshots and {Runs} runs deleted")]
	private partial void LogDone(int superseded, int rejected, int staged, int runs);
	#endregion
}
