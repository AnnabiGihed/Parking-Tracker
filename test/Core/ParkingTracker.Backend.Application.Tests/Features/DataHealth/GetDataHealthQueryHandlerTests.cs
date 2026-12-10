using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DataHealth.Queries.GetDataHealth;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Backend.Application.Tests.Features.DataHealth;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="GetDataHealthQueryHandler"/> with the area port replaced: every required source of
///              every area is listed, and a source nothing was published for is Missing.
/// </summary>
public sealed class GetDataHealthQueryHandlerTests
{
	#region Tests
	/// <summary>
	/// Verifies that a region without a published dataset lists each required source as Missing, and no area lists nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_AreaWithoutDatasets_ShouldListEveryRequiredSourceAsMissing()
	{
		var areas = Substitute.For<ICoverageAreaRepository>();
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));
		var handler = new GetDataHealthQueryHandler(areas, clock);
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<CoverageArea>>([]));

		var none = await handler.Handle(new GetDataHealthQuery(), CancellationToken.None);
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<CoverageArea>>([CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value]));
		var region = await handler.Handle(new GetDataHealthQuery(), CancellationToken.None);

		none.Value.Should().BeEmpty();
		region.Value.Should().Contain(entry => entry.Source == SourceKind.Works);
		region.Value.Should().OnlyContain(entry => entry.Status == FreshnessStatus.Missing && entry.Area == AreaCode.Region);
	}
	#endregion
}
