using System.Net;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Infrastructure.Features.OccupiedSpaces;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="OccupiedSpaceClient"/>: the order of the box, the positions of the answer, and every way to fail as a
///              failure, never as an empty map.
/// </summary>
public sealed class OccupiedSpaceClientTests
{
	#region Static Instances
	/// <summary>
	/// The box the tests read.
	/// </summary>
	private static readonly GeoBox Box = new(50.82, 4.35, 50.83, 4.37);
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the box is sent as west, south, east, north, and that the positions are read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_ShouldSendTheBoxAndReadThePositions()
	{
		using var handler = StubHttpMessageHandler.Always(HttpStatusCode.OK, """{"spaces":[{"latitude":50.825,"longitude":4.36}]}""");

		var result = await ClientOver(handler).ReadAsync(Box);

		result.Value.Should().Equal(new GeoPoint(50.825, 4.36));
		handler.Requests.Should().ContainSingle().Which.Should().EndWith("api/v1/occupied-spaces?bbox=4.35,50.82,4.37,50.83");
	}

	/// <summary>
	/// Verifies that an error status and an answer without the list are failures.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <param name="body">The body of the answer.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, "{}")]
	[InlineData(HttpStatusCode.OK, "{}")]
	[InlineData(HttpStatusCode.OK, "not json")]
	public async Task Read_UnusableAnswer_ShouldFail(HttpStatusCode status, string body)
	{
		using var handler = StubHttpMessageHandler.Always(status, body);

		(await ClientOver(handler).ReadAsync(Box)).IsFailure.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that an unreachable server and a time limit are failures, and that a cancel by the caller is not swallowed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_NoAnswer_ShouldFailButPassACancelOn()
	{
		using var down = new StubHttpMessageHandler((_, _) => throw new HttpRequestException("Down"));
		using var slow = new StubHttpMessageHandler((_, _) => throw new TaskCanceledException("Slow"));
		using var silent = StubHttpMessageHandler.Silent();
		using var cancelled = new CancellationTokenSource();
		await cancelled.CancelAsync();

		(await ClientOver(down).ReadAsync(Box)).IsFailure.Should().BeTrue();
		(await ClientOver(slow).ReadAsync(Box)).IsFailure.Should().BeTrue();
		await FluentActions.Awaiting(() => ClientOver(silent).ReadAsync(Box, cancelled.Token)).Should().ThrowAsync<OperationCanceledException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the client over a stub of the server.
	/// </summary>
	/// <param name="handler">The stub.</param>
	/// <returns>The client.</returns>
	private static OccupiedSpaceClient ClientOver(StubHttpMessageHandler handler)
	{
		return new OccupiedSpaceClient(new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://api.test/") });
	}
	#endregion
}
