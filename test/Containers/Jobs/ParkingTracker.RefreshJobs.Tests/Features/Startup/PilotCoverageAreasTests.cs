using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.RefreshJobs.Features.Startup;

namespace ParkingTracker.RefreshJobs.Tests.Features.Startup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="PilotCoverageAreas"/>: the seeds are the region and Bruxelles, each seed creates a valid
///              area, and every scheduled job is a job that the area serves.
/// </summary>
public sealed class PilotCoverageAreasTests
{
	#region All Tests
	/// <summary>
	/// Verifies that the seeds are the region and Bruxelles.
	/// </summary>
	[Fact]
	public void All_ShouldBeTheRegionAndBruxelles()
	{
		PilotCoverageAreas.All.Select(seed => seed.Code).Should().Equal("region", "bruxelles");
	}

	/// <summary>
	/// Verifies that each seed creates an area and that every job it schedules is one of the jobs of that area.
	/// </summary>
	[Fact]
	public void All_ShouldScheduleOnlyTheJobsOfEachArea()
	{
		foreach (var seed in PilotCoverageAreas.All)
		{
			var area = CoverageArea.Create(AreaCode.Create(seed.Code).Value, seed.Kind);

			area.IsSuccess.Should().BeTrue(seed.Code);
			area.Value.Jobs.Should().Contain(seed.Schedules.Keys, seed.Code);
			seed.Schedules.Values.Should().OnlyContain(schedule => schedule.Enabled);
		}
	}
	#endregion
}
