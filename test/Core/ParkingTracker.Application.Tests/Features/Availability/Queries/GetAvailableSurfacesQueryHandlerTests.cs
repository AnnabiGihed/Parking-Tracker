using NSubstitute;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Queries.GetAvailableSurfaces;
using ParkingTracker.Application.Features.Availability.Queries.ReadAvailableSegments;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.Availability.Queries;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="GetAvailableSurfacesQueryHandler"/>: the zone surfaces are read only when segments are listed, only
///              the surfaces of a listed segment are kept, and a failure of either read is passed on.
/// </summary>
public sealed class GetAvailableSurfacesQueryHandlerTests
{
	#region Test Infrastructure
	/// <summary>
	/// The mediator that answers the read of the segments.
	/// </summary>
	private readonly ISender sender = Substitute.For<ISender>();

	/// <summary>
	/// The port of the zone surfaces.
	/// </summary>
	private readonly IParkingBrusselsClient zones = Substitute.For<IParkingBrusselsClient>();

	/// <summary>
	/// Makes the read of the segments answer.
	/// </summary>
	/// <param name="state">The state.</param>
	/// <param name="keys">The listed keys.</param>
	private void Segments(AvailabilityLayerState state, params string[] keys)
	{
		sender.Send(Arg.Any<ReadAvailableSegmentsQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Success(new AvailableSegments(state, new HashSet<string>(keys, StringComparer.Ordinal), TimeSpan.FromSeconds(60))));
	}

	/// <summary>
	/// Builds a surface of a segment.
	/// </summary>
	/// <param name="id">The id of the surface.</param>
	/// <param name="segment">The segment key, or <see langword="null"/>.</param>
	/// <returns>The surface.</returns>
	private static ZoneSurface Surface(string id, string? segment) => new(id, "Rue", "Straat", "IXELLES", 1, null, new SurfaceShape([]), segment);
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that when no segment is listed the zones are not read, and the state and lifetime are passed on.
	/// </summary>
	/// <param name="state">The state without listed segments.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(AvailabilityLayerState.Off)]
	[InlineData(AvailabilityLayerState.NotEnabled)]
	[InlineData(AvailabilityLayerState.NoRecentSpot)]
	public async Task Handle_NothingListed_ShouldNotReadTheZones(AvailabilityLayerState state)
	{
		Segments(state);
		var handler = new GetAvailableSurfacesQueryHandler(sender, zones);

		var result = await handler.Handle(new GetAvailableSurfacesQuery(50.8, 4.3, 50.9, 4.4), CancellationToken.None);

		result.Value.State.Should().Be(state);
		result.Value.Surfaces.Should().BeEmpty();
		result.Value.Lifetime.Should().Be(TimeSpan.FromSeconds(60));
		await zones.DidNotReceiveWithAnyArgs().GetZonesAsync(default, default);
	}

	/// <summary>
	/// Verifies that only the surfaces of a listed segment are kept, and surfaces without a segment are dropped.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_Showing_ShouldKeepOnlySurfacesOfListedSegments()
	{
		Segments(AvailabilityLayerState.Showing, "k1");
		zones.GetZonesAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>())
			.Returns(Result.Success<IReadOnlyList<ZoneSurface>>([Surface("a", "k1"), Surface("b", "k2"), Surface("c", null), Surface("d", "k1")]));
		var handler = new GetAvailableSurfacesQueryHandler(sender, zones);

		var result = await handler.Handle(new GetAvailableSurfacesQuery(50.8, 4.3, 50.9, 4.4), CancellationToken.None);

		result.Value.State.Should().Be(AvailabilityLayerState.Showing);
		result.Value.Surfaces.Select(surface => surface.Id).Should().Equal("a", "d");
	}

	/// <summary>
	/// Verifies that a failed read of the segments is passed on and the zones are not read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_SegmentsFail_ShouldPassTheFailureOn()
	{
		var failure = new Error("ParkingApi.Unavailable", "x");
		sender.Send(Arg.Any<ReadAvailableSegmentsQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<AvailableSegments>(failure));
		var handler = new GetAvailableSurfacesQueryHandler(sender, zones);

		var result = await handler.Handle(new GetAvailableSurfacesQuery(50.8, 4.3, 50.9, 4.4), CancellationToken.None);

		result.Error.Should().Be(failure);
		await zones.DidNotReceiveWithAnyArgs().GetZonesAsync(default, default);
	}

	/// <summary>
	/// Verifies that a failed read of the zones is passed on, not shown as an empty layer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ZonesFail_ShouldPassTheFailureOn()
	{
		var failure = new Error("ParkingBrussels.Timeout", "x");
		Segments(AvailabilityLayerState.Showing, "k1");
		zones.GetZonesAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<IReadOnlyList<ZoneSurface>>(failure));
		var handler = new GetAvailableSurfacesQueryHandler(sender, zones);

		var result = await handler.Handle(new GetAvailableSurfacesQuery(50.8, 4.3, 50.9, 4.4), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(failure);
	}
	#endregion
}
