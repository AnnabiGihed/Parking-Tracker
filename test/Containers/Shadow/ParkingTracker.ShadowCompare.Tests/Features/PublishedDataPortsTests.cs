using NSubstitute;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetZones;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Infrastructure.PublishedDecisions;
using ParkingTracker.ShadowCompare.Features.Engines;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ShadowCompare.Tests.Features;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Proves how <see cref="PublishedDataPorts"/> maps a query result to a port result: rows pass, and a stale or failed result
///              becomes the stale or unavailable failure with the wording of the API client.
/// </summary>
public sealed class PublishedDataPortsTests
{
	#region Tests
	/// <summary>
	/// A stale query failure becomes the stale failure "{what} out of date".
	/// </summary>
	/// <returns>A task that completes when the test ended.</returns>
	[Fact]
	public async Task GetZones_WhenTheDataIsStale_ShouldFailAsStale()
	{
		var sender = Substitute.For<ISender>();
		_ = sender.Send(Arg.Any<GetZonesQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Failure<DataAnswer<ZoneSurface>>(PublishedDataErrors.Stale("old")));
		var result = await new PublishedDataPorts(sender).GetZonesAsync(new GeoBox(50.8, 4.3, 50.81, 4.31), CancellationToken.None);
		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be("ParkingApi.Stale");
		result.Error.Message.Should().Be("parking.brussels out of date");
	}

	/// <summary>
	/// Any other failure becomes the unavailable failure.
	/// </summary>
	/// <returns>A task that completes when the test ended.</returns>
	[Fact]
	public async Task GetZones_WhenTheQueryFails_ShouldFailAsUnavailable()
	{
		var sender = Substitute.For<ISender>();
		_ = sender.Send(Arg.Any<GetZonesQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Failure<DataAnswer<ZoneSurface>>(PublishedDataErrors.BoxTooLarge));
		var result = await new PublishedDataPorts(sender).GetZonesAsync(new GeoBox(50.8, 4.3, 50.81, 4.31), CancellationToken.None);
		result.Error.Code.Should().Be("ParkingApi.Unavailable");
	}

	/// <summary>
	/// A fresh answer passes its rows and the oldest verification time is kept; an answer with no freshness is stale.
	/// </summary>
	/// <returns>A task that completes when the test ended.</returns>
	[Fact]
	public async Task GetZones_WithAFreshAnswer_ShouldPassTheRowsAndKeepTheOldestTime()
	{
		var sender = Substitute.For<ISender>();
		var older = new DateTime(2026, 12, 4, 1, 0, 0, DateTimeKind.Utc);
		var freshness = new List<FreshnessEntry>
		{
			new(AreaCode.Create("bruxelles").Value, SourceKind.Zones, older.AddHours(2), FreshnessStatus.Fresh),
			new(AreaCode.Region, SourceKind.Zones, older, FreshnessStatus.Fresh),
		};
		_ = sender.Send(Arg.Any<GetZonesQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Success(new DataAnswer<ZoneSurface>([], freshness, "tag")));
		var ports = new PublishedDataPorts(sender);
		var result = await ports.GetZonesAsync(new GeoBox(50.8, 4.3, 50.81, 4.31), CancellationToken.None);
		result.IsSuccess.Should().BeTrue();
		ports.OldestVerifiedAtUtc.Should().Be(older);

		_ = sender.Send(Arg.Any<GetZonesQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Success(new DataAnswer<ZoneSurface>([], [], "tag")));
		(await ports.GetZonesAsync(new GeoBox(50.8, 4.3, 50.81, 4.31), CancellationToken.None)).Error.Code.Should().Be("ParkingApi.Stale");
	}
	#endregion
}
