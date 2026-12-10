using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Fetches;
using Pivot.Framework.Domain.Primitives;

namespace ParkingTracker.Domain.Features.RefreshRuns.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The step of a refresh run that fetched one source: its outcome, volume, duration, failure and snapshot, the run
///              history the admin app shows. It is a child of <see cref="RefreshRun"/>, which records at most one per source.
/// </summary>
public sealed class SourceFetch : Entity<SourceFetchId>
{
	#region Properties
	/// <summary>
	/// Gets the source of the step.
	/// </summary>
	public SourceKind Source { get; private set; }

	/// <summary>
	/// Gets what happened to the source.
	/// </summary>
	public StepOutcome Outcome { get; private set; }

	/// <summary>
	/// Gets the number of upstream requests, pages included.
	/// </summary>
	public int Requests { get; private set; }

	/// <summary>
	/// Gets the number of rows parsed.
	/// </summary>
	public int Rows { get; private set; }

	/// <summary>
	/// Gets the number of bytes received.
	/// </summary>
	public long Bytes { get; private set; }

	/// <summary>
	/// Gets how long the step took, measured by the clock of the run.
	/// </summary>
	public TimeSpan Duration { get; private set; }

	/// <summary>
	/// Gets why the step failed or was rejected, or <see langword="null"/> when it did not.
	/// </summary>
	public FailureCode? FailureCode { get; private set; }

	/// <summary>
	/// Gets the plain-text detail of the failure, or <see langword="null"/>.
	/// </summary>
	public string? FailureMessage { get; private set; }

	/// <summary>
	/// Gets the snapshot the step published, verified or refused, or <see langword="null"/> for a failed fetch.
	/// </summary>
	public DatasetSnapshotId? SnapshotId { get; private set; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SourceFetch"/> class for the persistence layer.
	/// </summary>
	private SourceFetch()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SourceFetch"/> class.
	/// </summary>
	/// <param name="report">What the job reported.</param>
	/// <param name="duration">How long the step took.</param>
	private SourceFetch(SourceFetchReport report, TimeSpan duration)
		: base(SourceFetchId.New())
	{
		Source = report.Source;
		Outcome = report.Outcome;
		Requests = report.Volume.Requests;
		Rows = report.Volume.Rows;
		Bytes = report.Volume.Bytes;
		Duration = duration;
		FailureCode = report.FailureCode;
		FailureMessage = report.FailureMessage;
		SnapshotId = report.SnapshotId;
	}
	#endregion

	#region Internal Methods
	/// <summary>
	/// Records a step; only <see cref="RefreshRun"/> does so.
	/// </summary>
	/// <param name="report">What the job reported.</param>
	/// <param name="duration">How long the step took, zero or more.</param>
	/// <returns>The step.</returns>
	internal static SourceFetch Record(SourceFetchReport report, TimeSpan duration)
	{
		return new SourceFetch(report, duration);
	}
	#endregion
}
