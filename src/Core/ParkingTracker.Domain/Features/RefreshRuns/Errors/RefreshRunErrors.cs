using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.RefreshRuns.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the refresh run and its source fetches; each code is stable and dotted.
/// </summary>
public static class RefreshRunErrors
{
	#region Static Instances
	/// <summary>
	/// A run was started with the retry trigger; a retry comes from the run it retries.
	/// </summary>
	public static readonly Error RetryMustFollowRun = new("RefreshRun.Trigger.RetryMustFollowRun", "A retry is started from the failed or abandoned run it retries.");

	/// <summary>
	/// A count of a fetch is negative.
	/// </summary>
	public static readonly Error VolumeInvalid = new("RefreshRun.Fetch.VolumeInvalid", "The requests, rows and bytes of a fetch are zero or more.");

	/// <summary>
	/// A run was completed without a required source.
	/// </summary>
	public static readonly Error RequiredSourcesEmpty = new("RefreshRun.RequiredSources.Empty", "A run completes against one or more required sources.");
	#endregion

	#region Public Methods
	/// <summary>
	/// Creates the error of a change to a run that has finished; a run finishes once.
	/// </summary>
	/// <param name="status">The final status of the run.</param>
	/// <returns>The error.</returns>
	public static Error AlreadyFinished(RunStatus status)
	{
		return new Error("RefreshRun.Status.AlreadyFinished", $"The run has finished as {status}.");
	}

	/// <summary>
	/// Creates the error of a second fetch of the same source in one run.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The error.</returns>
	public static Error SourceAlreadyRecorded(SourceKind source)
	{
		return new Error("RefreshRun.Fetch.SourceAlreadyRecorded", $"The run already has a step for {source}.");
	}

	/// <summary>
	/// Creates the error of a retry of a run that did not fail or was not abandoned.
	/// </summary>
	/// <param name="status">The status of the run.</param>
	/// <returns>The error.</returns>
	public static Error RetryNotAllowed(RunStatus status)
	{
		return new Error("RefreshRun.Retry.NotAllowed", $"A {status} run is not retried; only a failed or abandoned one is.");
	}
	#endregion
}
