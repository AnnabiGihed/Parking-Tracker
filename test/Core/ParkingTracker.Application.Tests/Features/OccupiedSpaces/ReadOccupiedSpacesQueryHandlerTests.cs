using NSubstitute;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Queries.ReadOccupiedSpaces;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="ReadOccupiedSpacesQueryHandler"/>: it asks nothing while the feature is off, and passes the box and the
///              answer, or the failure, on.
/// </summary>
public sealed class ReadOccupiedSpacesQueryHandlerTests
{
	#region Static Instances
	/// <summary>
	/// The query of the tests.
	/// </summary>
	private static readonly ReadOccupiedSpacesQuery Query = new(50.82, 4.35, 50.83, 4.37);
	#endregion

	#region Fields
	/// <summary>
	/// The client configuration.
	/// </summary>
	private readonly IClientConfigProvider config = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// The port to the server.
	/// </summary>
	private readonly IOccupiedSpaceClient client = Substitute.For<IOccupiedSpaceClient>();
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that nothing is asked while the feature is off.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_SwitchedOff_ShouldAskNothing()
	{
		config.Current.Returns(ClientConfigSnapshot.Default);

		var result = await new ReadOccupiedSpacesQueryHandler(config, client).Handle(Query, CancellationToken.None);

		result.Value.Should().BeEmpty();
		client.ReceivedCalls().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the box is passed on, and that a failure stays a failure instead of an empty map.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_SwitchedOn_ShouldPassTheAnswerOrTheFailureOn()
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { OccupiedSpaces = true });
		var space = new GeoPoint(50.825, 4.36);
		client.ReadAsync(new GeoBox(50.82, 4.35, 50.83, 4.37), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<GeoPoint>>([space]), Result.Failure<IReadOnlyList<GeoPoint>>(new Error("x", "y")));
		var handler = new ReadOccupiedSpacesQueryHandler(config, client);

		(await handler.Handle(Query, CancellationToken.None)).Value.Should().Equal(space);
		(await handler.Handle(Query, CancellationToken.None)).IsFailure.Should().BeTrue();
	}
	#endregion
}
