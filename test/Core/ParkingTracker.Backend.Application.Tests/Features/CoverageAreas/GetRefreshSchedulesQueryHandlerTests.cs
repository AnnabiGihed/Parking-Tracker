using NSubstitute;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Queries.GetRefreshSchedules;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.Backend.Application.Tests.Features.CoverageAreas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="GetRefreshSchedulesQueryHandler"/> with the repository replaced: every schedule of every area
///              is listed once, ordered by area code and job, with its cron expression and its enabled flag.
/// </summary>
public sealed class GetRefreshSchedulesQueryHandlerTests
{
	#region Handle Tests
	/// <summary>
	/// Verifies that the schedules are listed in the order of area code then job.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShouldListTheSchedulesOrderedByAreaThenJob()
	{
		var now = new DateTimeOffset(2026, 12, 2, 4, 0, 0, TimeSpan.Zero);
		var region = CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;
		_ = region.ChangeSchedule(RefreshJob.Roadworks, RefreshSchedule.Create("*/20 * * * *", true).Value, now);
		_ = region.ChangeSchedule(RefreshJob.Daily, RefreshSchedule.Create("30 2 * * *", false).Value, now);
		var city = CoverageArea.Create(AreaCode.Create("bruxelles").Value, AreaKind.Municipality).Value;
		_ = city.ChangeSchedule(RefreshJob.Daily, RefreshSchedule.Create("0 3 * * *", true).Value, now);
		var areas = Substitute.For<ICoverageAreaRepository>();
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<CoverageArea>>([region, city]));

		var result = await new GetRefreshSchedulesQueryHandler(areas).Handle(new GetRefreshSchedulesQuery(), CancellationToken.None);

		result.Value.Select(entry => (entry.AreaCode, entry.Job, entry.Cron, entry.Enabled)).Should().Equal(
			("bruxelles", RefreshJob.Daily, "0 3 * * *", true),
			("region", RefreshJob.Daily, "30 2 * * *", false),
			("region", RefreshJob.Roadworks, "*/20 * * * *", true));
	}

	/// <summary>
	/// Verifies that no area gives an empty list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithNoArea_ShouldReturnAnEmptyList()
	{
		var areas = Substitute.For<ICoverageAreaRepository>();
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<CoverageArea>>([]));

		var result = await new GetRefreshSchedulesQueryHandler(areas).Handle(new GetRefreshSchedulesQuery(), CancellationToken.None);

		result.Value.Should().BeEmpty();
	}
	#endregion
}
