using Hangfire;
using ParkingTracker.Backend.Application.Features.Availability.Commands.RebuildSegments;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.RefreshJobs.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "availability:segments" (ADR-0045 section 1): rebuilds the street segments of spot availability from
///              the published zone surfaces. It runs for every area daily at 04:40, after the last municipality refresh (04:15), as the safety
///              net, and for one area when its zones are published (<c>ZonesPublishedHandler</c>). The rebuild is idempotent, so a run
///              without a new zones snapshot changes nothing. It is never retried, as the next run is the retry. One run at a time: a run
///              waits up to <see cref="LockWaitSeconds"/> seconds for the lock instead of failing, because many areas publish close
///              together; the longest holder is a full rebuild of a few seconds, and the bound keeps a stuck holder from holding both
///              workers for ever.
/// </summary>
[AutomaticRetry(Attempts = 0)]
[DisableConcurrentExecution(AvailabilitySegmentsJob.LockWaitSeconds)]
public sealed partial class AvailabilitySegmentsJob
{
	#region Constants
	/// <summary>
	/// The identifier of the recurring job; Hangfire stores it together with the type name, so neither changes once deployed.
	/// </summary>
	public const string RecurringJobId = "availability:segments";

	/// <summary>
	/// The seconds a run waits for the one-at-a-time lock.
	/// </summary>
	public const int LockWaitSeconds = 300;
	#endregion

	#region Fields
	/// <summary>
	/// Sends the command.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<AvailabilitySegmentsJob> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilitySegmentsJob"/> class.
	/// </summary>
	/// <param name="sender">Sends the command.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AvailabilitySegmentsJob(ISender sender, ILogger<AvailabilitySegmentsJob> logger)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(logger);
		this.sender = sender;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Rebuilds the segments and logs how many were produced, retired and deleted, and warns for each area that was kept.
	/// </summary>
	/// <param name="areaCode">The code of the one area to rebuild, or <see langword="null"/> for every area.</param>
	/// <param name="cancellationToken">Cancels the rebuild.</param>
	/// <returns>A task that completes when the segments are written.</returns>
	/// <exception cref="InvalidOperationException">The rebuild failed.</exception>
	public async Task RunAsync(string? areaCode, CancellationToken cancellationToken)
	{
		var result = await sender.Send(new RebuildAvailabilitySegmentsCommand(areaCode), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			throw new InvalidOperationException($"The segment rebuild failed: {result.Error.Code}");
		}

		LogDone(areaCode ?? "all", result.Value.Produced, result.Value.Retired, result.Value.Deleted);
		foreach (var kept in result.Value.AreasKept ?? [])
		{
			LogKept(kept);
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs the end of the rebuild.
	/// </summary>
	/// <param name="scope">The area code, or <c>all</c>.</param>
	/// <param name="produced">The segments produced.</param>
	/// <param name="retired">The segments retired.</param>
	/// <param name="deleted">The retired segments deleted.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Availability segments rebuilt for {Scope}: {Produced} produced, {Retired} retired, {Deleted} deleted")]
	private partial void LogDone(string scope, int produced, int retired, int deleted);

	/// <summary>
	/// Warns that an area produced no segment and kept the ones stored.
	/// </summary>
	/// <param name="areaCode">The area code.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The zones of area {AreaCode} produced no segment; its stored segments were kept")]
	private partial void LogKept(string areaCode);
	#endregion
}
