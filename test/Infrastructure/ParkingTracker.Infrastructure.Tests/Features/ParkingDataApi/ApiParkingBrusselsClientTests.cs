using NSubstitute;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Tests.Features.ParkingDataApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of <see cref="ApiParkingBrusselsClient"/> (ADR-0043 section 3): the zones, spaces and mailles come from the API client and
///              a failure of the API is returned as it is, never replaced by the upstream answer; only the maille options of the card form come
///              from the upstream client, because the API endpoint needs the municipality that the port does not carry yet.
/// </summary>
public sealed class ApiParkingBrusselsClientTests
{
	#region Constants
	/// <summary>
	/// A failure code of the API.
	/// </summary>
	private const string ApiFailureCode = "ParkingApi.Unavailable";
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// A box in Brussels.
	/// </summary>
	private static readonly GeoBox Box = new(50.82, 4.36, 50.83, 4.37);

	/// <summary>
	/// Builds the client over a substitute for each side.
	/// </summary>
	/// <returns>The API side, the upstream side and the client under test.</returns>
	private static (IParkingBrusselsClient Api, IParkingBrusselsClient Upstream, ApiParkingBrusselsClient Client) Build()
	{
		var api = Substitute.For<IParkingBrusselsClient>();
		var upstream = Substitute.For<IParkingBrusselsClient>();
		return (api, upstream, new ApiParkingBrusselsClient(api, upstream));
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the zones, the spaces and the mailles are read from the API client only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesSpacesAndMailles_ShouldReadTheApiOnly()
	{
		var (api, upstream, client) = Build();
		api.GetZonesAsync(Box, Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<ZoneSurface>>([]));
		api.GetSpacesAsync(Box, Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<ReservedSpace>>([]));
		api.GetMaillesAsync(Box, Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<SectorMaille>>([]));

		(await client.GetZonesAsync(Box, CancellationToken.None)).IsSuccess.Should().BeTrue();
		(await client.GetSpacesAsync(Box, CancellationToken.None)).IsSuccess.Should().BeTrue();
		(await client.GetMaillesAsync(Box, CancellationToken.None)).IsSuccess.Should().BeTrue();

		await api.Received(1).GetZonesAsync(Box, Arg.Any<CancellationToken>());
		await api.Received(1).GetSpacesAsync(Box, Arg.Any<CancellationToken>());
		await api.Received(1).GetMaillesAsync(Box, Arg.Any<CancellationToken>());
		upstream.ReceivedCalls().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failure of the API is returned as it is and the upstream client is never asked: no fallback exists.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_WhenTheApiFails_ShouldReturnTheFailureWithoutAskingUpstream()
	{
		var (api, upstream, client) = Build();
		api.GetZonesAsync(Box, Arg.Any<CancellationToken>()).Returns(Result.Failure<IReadOnlyList<ZoneSurface>>(new Error(ApiFailureCode, "The API is down.")));

		var result = await client.GetZonesAsync(Box, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(ApiFailureCode);
		upstream.ReceivedCalls().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the maille options come from the upstream client, the one call the API cannot answer yet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetMailleOptionsAsync_ShouldComeFromTheUpstreamClient()
	{
		var (api, upstream, client) = Build();
		upstream.GetMailleOptionsAsync(Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<MailleOption>>([]));

		var result = await client.GetMailleOptionsAsync(CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		await upstream.Received(1).GetMailleOptionsAsync(Arg.Any<CancellationToken>());
		api.ReceivedCalls().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a missing client is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithAMissingClient_ShouldThrow()
	{
		var client = Substitute.For<IParkingBrusselsClient>();

		FluentActions.Invoking(() => new ApiParkingBrusselsClient(null!, client)).Should().Throw<ArgumentNullException>();
		FluentActions.Invoking(() => new ApiParkingBrusselsClient(client, null!)).Should().Throw<ArgumentNullException>();
	}
	#endregion
}
