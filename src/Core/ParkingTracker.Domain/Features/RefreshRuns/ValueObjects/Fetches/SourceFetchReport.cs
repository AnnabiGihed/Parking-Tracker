using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;

namespace ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Fetches;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the job reports about one source of a refresh run before the run records it as a step. A factory per outcome
///              keeps the combinations valid: a published or unchanged step names its snapshot and carries no failure, a rejected
///              step names the refused snapshot and its code, and a failed step carries a code.
/// </summary>
public sealed record SourceFetchReport
{
	#region Constants
	/// <summary>
	/// The longest failure message kept; the code says what failed, the message only helps reading the logs.
	/// </summary>
	public const int MaximumMessageLength = 500;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the source of the step.
	/// </summary>
	public SourceKind Source { get; }

	/// <summary>
	/// Gets what happened to the source.
	/// </summary>
	public StepOutcome Outcome { get; }

	/// <summary>
	/// Gets how much the fetch moved.
	/// </summary>
	public FetchVolume Volume { get; }

	/// <summary>
	/// Gets the snapshot the step published, verified or refused, or <see langword="null"/> for a failed fetch.
	/// </summary>
	public DatasetSnapshotId? SnapshotId { get; }

	/// <summary>
	/// Gets why the step failed or was rejected, or <see langword="null"/> when it did not.
	/// </summary>
	public FailureCode? FailureCode { get; }

	/// <summary>
	/// Gets the plain-text detail of the failure, without personal data, or <see langword="null"/>.
	/// </summary>
	public string? FailureMessage { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SourceFetchReport"/> class.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="outcome">What happened.</param>
	/// <param name="volume">How much the fetch moved.</param>
	/// <param name="snapshotId">The snapshot of the step.</param>
	/// <param name="failure">The code and message of a failure.</param>
	private SourceFetchReport(SourceKind source, StepOutcome outcome, FetchVolume volume, DatasetSnapshotId? snapshotId, (FailureCode Code, string? Message)? failure)
	{
		ArgumentNullException.ThrowIfNull(volume);
		Source = source;
		Outcome = outcome;
		Volume = volume;
		SnapshotId = snapshotId;
		FailureCode = failure?.Code;
		FailureMessage = Shorten(failure?.Message);
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Reports a source whose snapshot the coverage area published.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="snapshotId">The published snapshot.</param>
	/// <param name="volume">How much the fetch moved.</param>
	/// <returns>The report.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="volume"/> is <see langword="null"/>.</exception>
	public static SourceFetchReport Published(SourceKind source, DatasetSnapshotId snapshotId, FetchVolume volume)
	{
		ArgumentNullException.ThrowIfNull(snapshotId);
		return new SourceFetchReport(source, StepOutcome.Published, volume, snapshotId, null);
	}

	/// <summary>
	/// Reports a source whose content was the same as the published dataset.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="snapshotId">The snapshot that was compared.</param>
	/// <param name="volume">How much the fetch moved.</param>
	/// <returns>The report.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="volume"/> is <see langword="null"/>.</exception>
	public static SourceFetchReport Unchanged(SourceKind source, DatasetSnapshotId snapshotId, FetchVolume volume)
	{
		ArgumentNullException.ThrowIfNull(snapshotId);
		return new SourceFetchReport(source, StepOutcome.Unchanged, volume, snapshotId, null);
	}

	/// <summary>
	/// Reports a source whose snapshot had invalid rows or was refused by the publication guard.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="snapshotId">The refused snapshot.</param>
	/// <param name="volume">How much the fetch moved.</param>
	/// <param name="failureCode">Why it was refused.</param>
	/// <param name="failureMessage">The plain-text detail, without personal data; cut to 500 characters.</param>
	/// <returns>The report.</returns>
	/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
	public static SourceFetchReport Rejected(SourceKind source, DatasetSnapshotId snapshotId, FetchVolume volume, FailureCode failureCode, string? failureMessage)
	{
		ArgumentNullException.ThrowIfNull(snapshotId);
		ArgumentNullException.ThrowIfNull(failureCode);
		return new SourceFetchReport(source, StepOutcome.Rejected, volume, snapshotId, (failureCode, failureMessage));
	}

	/// <summary>
	/// Reports a source that could not be fetched or parsed.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="volume">How much the fetch moved before it failed.</param>
	/// <param name="failureCode">Why it failed, such as <c>ParkingBrussels.Timeout</c>.</param>
	/// <param name="failureMessage">The plain-text detail, without personal data; cut to 500 characters.</param>
	/// <returns>The report.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="volume"/> or <paramref name="failureCode"/> is <see langword="null"/>.</exception>
	public static SourceFetchReport Failed(SourceKind source, FetchVolume volume, FailureCode failureCode, string? failureMessage)
	{
		ArgumentNullException.ThrowIfNull(failureCode);
		return new SourceFetchReport(source, StepOutcome.Failed, volume, null, (failureCode, failureMessage));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Trims a failure message and cuts it to the longest length kept.
	/// </summary>
	/// <param name="message">The message.</param>
	/// <returns>The kept message, or <see langword="null"/> when it is blank.</returns>
	private static string? Shorten(string? message)
	{
		var trimmed = message?.Trim();
		if (string.IsNullOrEmpty(trimmed))
		{
			return null;
		}

		return trimmed.Length <= MaximumMessageLength ? trimmed : trimmed[..MaximumMessageLength];
	}
	#endregion
}
