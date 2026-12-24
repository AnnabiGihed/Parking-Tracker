using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.CarParks.Services;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.CarParks.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CarParkDirectory"/> (ADR-0055): it reads the whole region in tiles that the API accepts, once a
///              day, keeps the last complete list, and tries again after a failure.
/// </summary>
public sealed class CarParkDirectoryTests : IDisposable
{
	#region Constants
	/// <summary>
	/// How many tiles cover the region.
	/// </summary>
	private const int TileCount = 16;
	#endregion

	#region Static Instances
	/// <summary>
	/// A car park that every tile answers, as one on an edge would be.
	/// </summary>
	private static readonly CarPark Centre = new(new GeoPoint(50.85, 4.35), "Centre", string.Empty, null, null, null, null, null);

	/// <summary>
	/// The longest that a test waits for the background reading.
	/// </summary>
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
	#endregion

	#region Fields
	/// <summary>
	/// The clock of the tests.
	/// </summary>
	private readonly FakeTimeProvider clock = new();

	/// <summary>
	/// The API.
	/// </summary>
	private readonly IMobilityLayersClient client = Substitute.For<IMobilityLayersClient>();

	/// <summary>
	/// The container the client is taken from.
	/// </summary>
	private readonly ServiceProvider provider;

	/// <summary>
	/// The list under test.
	/// </summary>
	private readonly CarParkDirectory directory;

	/// <summary>
	/// The tiles that were asked for.
	/// </summary>
	private readonly System.Collections.Concurrent.ConcurrentQueue<GeoBox> asked = new();

	/// <summary>
	/// Whether the API fails from the second tile on.
	/// </summary>
	private volatile bool isFailing;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarParkDirectoryTests"/> class with an API that answers.
	/// </summary>
	public CarParkDirectoryTests()
	{
		client.GetCarParksAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(call =>
		{
			asked.Enqueue(call.Arg<GeoBox>());
			return isFailing && asked.Count % 2 == 0
				? Result.Failure<IReadOnlyList<CarPark>>(new Error("Mobility.Unavailable", "Down"))
				: Result.Success<IReadOnlyList<CarPark>>([Centre]);
		});
		provider = new ServiceCollection().AddScoped(_ => client).BuildServiceProvider(validateScopes: true);
		directory = new CarParkDirectory(provider.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<CarParkDirectory>.Instance);
	}
	#endregion

	#region IDisposable Implementation
	/// <summary>
	/// Ends the reading.
	/// </summary>
	public void Dispose()
	{
		directory.Dispose();
		provider.Dispose();
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Moves the clock on until the API was asked often enough; the reading runs on another thread, so it may not wait yet when the clock
	/// first moves.
	/// </summary>
	/// <param name="count">How many requests are expected in all.</param>
	/// <param name="step">How far the clock moves each time.</param>
	/// <returns>A task that completes when they were made.</returns>
	private async Task AdvanceUntilAskedAsync(int count, TimeSpan step)
	{
		using var limit = new CancellationTokenSource(Patience);
		while (asked.Count < count)
		{
			clock.Advance(step);
			await Task.Delay(5, limit.Token).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Waits until something holds.
	/// </summary>
	/// <param name="condition">What must hold.</param>
	/// <returns>A task that completes when it does.</returns>
	private static async Task UntilAsync(Func<bool> condition)
	{
		using var limit = new CancellationTokenSource(Patience);
		while (!condition())
		{
			await Task.Delay(5, limit.Token).ConfigureAwait(false);
		}
	}
	#endregion

	#region Reading Tests
	/// <summary>
	/// Verifies that the region is read in tiles within the limits of the API and that a car park on an edge is kept once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartReading_ApiAnswers_ShouldReadTheRegionOnce()
	{
		directory.CarParks.Should().BeEmpty();

		directory.StartReading();
		directory.StartReading();
		await UntilAsync(() => directory.CarParks.Count > 0);

		directory.CarParks.Should().Equal(Centre);
		asked.Should().HaveCount(TileCount).And.OnlyHaveUniqueItems();
		asked.Should().OnlyContain(tile => tile.North - tile.South <= 0.05 && tile.East - tile.West <= 0.08);
		(asked.Min(tile => tile.South), asked.Min(tile => tile.West), asked.Max(tile => tile.North), asked.Max(tile => tile.East)).Should().Be((50.75, 4.23, 50.93, 4.49));
	}

	/// <summary>
	/// Verifies that a list with a missing tile is not taken, and that the reading is tried again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartReading_TileFails_ShouldStayEmptyAndTryAgain()
	{
		isFailing = true;
		directory.StartReading();
		await UntilAsync(() => asked.Count == 2);
		directory.CarParks.Should().BeEmpty();

		isFailing = false;
		await AdvanceUntilAskedAsync(TileCount + 2, CarParkDirectory.RetryAfter);

		await UntilAsync(() => directory.CarParks.Count == 1);
	}

	/// <summary>
	/// Verifies that the list is read again after a day and that a failure keeps the last complete one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartReading_LaterReadingFails_ShouldKeepTheList()
	{
		directory.StartReading();
		await UntilAsync(() => directory.CarParks.Count == 1);
		isFailing = true;

		await AdvanceUntilAskedAsync(TileCount + 2, CarParkDirectory.RefreshEvery);

		directory.CarParks.Should().Equal(Centre);
	}

	/// <summary>
	/// Verifies that nothing is asked after the reading was stopped, and that it can start again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StopReading_ThenStart_ShouldReadAgain()
	{
		directory.StartReading();
		await UntilAsync(() => directory.CarParks.Count == 1);

		directory.StopReading();
		clock.Advance(CarParkDirectory.RefreshEvery + CarParkDirectory.RefreshEvery);
		asked.Should().HaveCount(TileCount);
		directory.CarParks.Should().Equal(Centre);

		directory.StartReading();
		await UntilAsync(() => asked.Count == TileCount * 2);
	}
	#endregion
}
