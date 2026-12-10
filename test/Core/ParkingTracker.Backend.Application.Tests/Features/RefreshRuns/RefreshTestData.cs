using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;

namespace ParkingTracker.Backend.Application.Tests.Features.RefreshRuns;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builders shared by the tests of the refresh pipeline handlers: the region area, a running run, and a content hash.
/// </summary>
internal static class RefreshTestData
{
	#region Static Instances
	/// <summary>
	/// The day the runs are scheduled for.
	/// </summary>
	internal static readonly DateOnly Day = new(2026, 12, 2);
	#endregion

	#region Methods
	/// <summary>
	/// Creates the region area.
	/// </summary>
	/// <returns>The area, with no published dataset.</returns>
	internal static CoverageArea Region() => CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;

	/// <summary>
	/// Starts a running run of the region.
	/// </summary>
	/// <param name="job">The job of the run.</param>
	/// <param name="clock">The clock of the run.</param>
	/// <returns>The running run.</returns>
	internal static RefreshRun RunOf(RefreshJob job, TimeProvider clock) => RefreshRun.Start(AreaCode.Region, job, RunTrigger.Scheduled, Day, clock).Value;

	/// <summary>
	/// Creates a content hash of one repeated character.
	/// </summary>
	/// <param name="letter">The hexadecimal character.</param>
	/// <returns>The hash.</returns>
	internal static ContentHash Hash(char letter) => ContentHash.Create(new string(letter, 64)).Value;
	#endregion
}
