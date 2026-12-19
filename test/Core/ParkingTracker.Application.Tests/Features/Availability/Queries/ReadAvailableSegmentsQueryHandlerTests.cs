using NSubstitute;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Queries.ReadAvailableSegments;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.Availability.Queries;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="ReadAvailableSegmentsQueryHandler"/>: the five answers of the layer (off, not enabled, no recent spot,
///              showing, and a failed read), and that nothing is read while the client configuration says the feature is off.
/// </summary>
public sealed class ReadAvailableSegmentsQueryHandlerTests
{
	#region Test Infrastructure
	/// <summary>
	/// The client configuration.
	/// </summary>
	private readonly IClientConfigProvider config = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// The client of the read.
	/// </summary>
	private readonly IAvailabilityReadClient client = Substitute.For<IAvailabilityReadClient>();

	/// <summary>
	/// Builds the handler with the feature on or off.
	/// </summary>
	/// <param name="offered">Whether client-config says that availability is on.</param>
	/// <returns>The handler.</returns>
	private ReadAvailableSegmentsQueryHandler Build(bool offered = true)
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { Availability = offered });
		return new ReadAvailableSegmentsQueryHandler(config, client);
	}

	/// <summary>
	/// Makes the client answer.
	/// </summary>
	/// <param name="areas">The enabled areas.</param>
	/// <param name="available">The available segments.</param>
	private void Answer(string[] areas, string[] available)
	{
		client.ReadAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new AvailabilityRead(DateTimeOffset.UnixEpoch, areas, available, TimeSpan.FromSeconds(60))));
	}
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that with the feature off the answer is Off and the server is not asked.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_FeatureOff_ShouldAnswerOffWithoutReading()
	{
		var result = await Build(offered: false).Handle(new ReadAvailableSegmentsQuery(50.8, 4.3, 50.9, 4.4), CancellationToken.None);

		result.Value.State.Should().Be(AvailabilityLayerState.Off);
		await client.DidNotReceiveWithAnyArgs().ReadAsync(default, default);
	}

	/// <summary>
	/// Verifies that an answer without an enabled area is NotEnabled and carries no key.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_NoEnabledArea_ShouldAnswerNotEnabled()
	{
		Answer([], []);

		var result = await Build().Handle(new ReadAvailableSegmentsQuery(50.8, 4.3, 50.9, 4.4), CancellationToken.None);

		result.Value.State.Should().Be(AvailabilityLayerState.NotEnabled);
		result.Value.Keys.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an enabled area without a listed segment is NoRecentSpot.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_EnabledAreaWithoutSegments_ShouldAnswerNoRecentSpot()
	{
		Answer(["ixelles"], []);

		var result = await Build().Handle(new ReadAvailableSegmentsQuery(50.8, 4.3, 50.9, 4.4), CancellationToken.None);

		result.Value.State.Should().Be(AvailabilityLayerState.NoRecentSpot);
	}

	/// <summary>
	/// Verifies that listed segments are Showing, with their keys and the lifetime of the answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ListedSegments_ShouldAnswerShowingWithTheKeys()
	{
		Answer(["ixelles"], ["k1", "k2", "k1"]);

		var result = await Build().Handle(new ReadAvailableSegmentsQuery(50.8, 4.3, 50.9, 4.4), CancellationToken.None);

		result.Value.State.Should().Be(AvailabilityLayerState.Showing);
		result.Value.Keys.Should().BeEquivalentTo("k1", "k2");
		result.Value.Lifetime.Should().Be(TimeSpan.FromSeconds(60));
		await client.Received(1).ReadAsync(new GeoBox(50.8, 4.3, 50.9, 4.4), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed read is a failure, never an empty answer: "could not look" is not "nothing there".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ReadFails_ShouldPassTheFailureOn()
	{
		var failure = new Error("ParkingApi.Unavailable", "x");
		client.ReadAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<AvailabilityRead>(failure));

		var result = await Build().Handle(new ReadAvailableSegmentsQuery(50.8, 4.3, 50.9, 4.4), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(failure);
	}
	#endregion
}
