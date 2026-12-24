using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.AccountResources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests the parked car on the server (ADR-0043): the copy in memory, the single pending write that is retried, the rule that the newer
///              <c>parkedAt</c> wins on a <c>412</c>, and the drop of a write that the server refuses for good.
/// </summary>
public sealed class SessionResourceTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The moment the tests start.
	/// </summary>
	private static readonly DateTimeOffset Start = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// The scripted port of the session.
	/// </summary>
	private readonly IParkingSessionClient client = Substitute.For<IParkingSessionClient>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(Start);

	/// <summary>
	/// The resource under test.
	/// </summary>
	private readonly SessionResource resource;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SessionResourceTests"/> class.
	/// </summary>
	public SessionResourceTests()
	{
		resource = new SessionResource(client, clock, NullLogger<SessionResource>.Instance);
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that a car is saved with a create (no revision) and that the revision of the answer is kept.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_Car_ShouldCreateTheSessionAndKeepTheRevision()
	{
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));

		await resource.ChangeAsync(Car(Start));

		await client.Received(1).PutAsync(Arg.Is<ParkingSessionDocument>(document => document.ParkedAt == Start && document.Decision == null), null, Arg.Any<CancellationToken>());
		resource.Pending.Should().Be(PendingWrite.None);
		(await resource.GetAsync()).Value.Car!.Time.Should().Be(Start);
	}

	/// <summary>
	/// Verifies that a write that cannot be made stays pending, the memory copy is served, and the next flush writes it.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_Offline_ShouldStayPendingServeMemoryAndFlushLater()
	{
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceWrite>(AccountErrors.Network()), Result.Failure<ResourceWrite>(AccountErrors.Network()), Result.Success(ResourceWrite.Saved(2)));

		await resource.ChangeAsync(Car(Start));

		resource.Pending.Should().Be(PendingWrite.Write);
		(await resource.GetAsync()).Value.Car!.Time.Should().Be(Start);
		await client.DidNotReceiveWithAnyArgs().GetAsync(null);

		var flushed = await resource.FlushAsync();

		flushed.Should().BeTrue();
		resource.Pending.Should().Be(PendingWrite.None);
	}

	/// <summary>
	/// Verifies that only the latest change is owed: two offline changes make one write.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_TwoOfflineChanges_ShouldWriteOnlyTheLatest()
	{
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceWrite>(AccountErrors.Network()));
		await resource.ChangeAsync(Car(Start));
		await resource.ChangeAsync(Car(Start.AddMinutes(5)));
		client.ClearReceivedCalls();
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));

		_ = await resource.FlushAsync();

		await client.Received(1).PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>());
		await client.Received(1).PutAsync(Arg.Is<ParkingSessionDocument>(document => document.ParkedAt == Start.AddMinutes(5)), Arg.Any<long?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the accuracy of the saved car goes to the server, and that a value the server would refuse is left out, so that it never
	/// costs the driver the saved car.
	/// </summary>
	/// <param name="accuracy">The accuracy of the saved car.</param>
	/// <param name="expected">The accuracy in the document.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(8.0, 8.0)]
	[InlineData(0.0, 0.0)]
	[InlineData(10000.0, 10000.0)]
	[InlineData(20000.0, null)]
	[InlineData(-1.0, null)]
	[InlineData(null, null)]
	public async Task ChangeAsync_CarWithAccuracy_ShouldSendOnlyWhatTheServerAccepts(double? accuracy, double? expected)
	{
		var sent = new List<ParkingSessionDocument>();
		client.PutAsync(Arg.Do<ParkingSessionDocument>(sent.Add), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));

		await resource.ChangeAsync(Car(Start) with { AccuracyMetres = accuracy });

		sent.Should().ContainSingle().Which.AccuracyMeters.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a confirmed space is told to the server, survives a change of the timer, and is read back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChangeAsync_ConfirmedSpace_ShouldKeepTheConfirmationThroughATimerChange()
	{
		var sent = new List<ParkingSessionDocument>();
		client.PutAsync(Arg.Do<ParkingSessionDocument>(sent.Add), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));

		await resource.ChangeAsync(Car(Start));
		await resource.ChangeAsync(Car(Start) with { SpaceConfirmed = true });
		await resource.ChangeAsync(ParkingTimer.StartingAt(60, Start));

		sent.Select(document => document.SpaceConfirmed).Should().Equal(false, true, true);
		resource.Forget();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(1, sent[^1])));
		(await resource.GetAsync()).Value.Car!.SpaceConfirmed.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a <c>412</c> with a newer session on the server keeps the server's session and drops the pending write.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_StaleAndServerNewer_ShouldKeepTheServersSession()
	{
		var theirs = new ParkingSessionDocument(Start.AddMinutes(30), 50.84, 4.35, 12, "Rue", null, null);
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(5, theirs)));

		await resource.ChangeAsync(Car(Start));

		resource.Pending.Should().Be(PendingWrite.None);
		(await resource.GetAsync()).Value.Car!.Time.Should().Be(Start.AddMinutes(30));
		(await resource.GetAsync()).Value.Car!.AccuracyMetres.Should().Be(12);
	}

	/// <summary>
	/// Verifies that a <c>412</c> with an older session on the server writes ours again on the new revision.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_StaleAndOursNewer_ShouldWriteAgainOnTheNewRevision()
	{
		var theirs = new ParkingSessionDocument(Start.AddMinutes(-30), 50.84, 4.35, null, null, null, null);
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), 5, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(6)));
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(5, theirs)));

		await resource.ChangeAsync(Car(Start));

		resource.Pending.Should().Be(PendingWrite.None);
		await client.Received(1).PutAsync(Arg.Any<ParkingSessionDocument>(), 5, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a refusal that a retry does not fix drops the write and forgets the copy.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_Rejected_ShouldDropTheWrite()
	{
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Rejected(400)));
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));

		await resource.ChangeAsync(Car(Start));

		resource.Pending.Should().Be(PendingWrite.None);
		(await resource.GetAsync()).Value.Car.Should().BeNull();
	}

	/// <summary>
	/// Verifies that forgetting the car deletes the session with the revision the phone holds.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ClearCarAsync_AfterASave_ShouldDeleteWithTheRevision()
	{
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(3)));
		client.DeleteAsync(Arg.Any<long>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(0)));
		await resource.ChangeAsync(Car(Start));

		await resource.ClearCarAsync();

		await client.Received(1).DeleteAsync(3, Arg.Any<CancellationToken>());
		resource.Pending.Should().Be(PendingWrite.None);
		(await resource.GetAsync()).Value.Car.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a car that was never loaded while offline is a failure, never "no car".
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetAsync_NeverLoadedAndOffline_ShouldFail()
	{
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceRead<ParkingSessionDocument>>(AccountErrors.Network()));

		var result = await resource.GetAsync();

		result.IsFailure.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a copy older than the fresh period is asked again with its revision, and that a 304 keeps it.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetAsync_StaleCopy_ShouldRevalidateWithTheRevision()
	{
		var document = new ParkingSessionDocument(Start, 50.84, 4.35, null, null, null, null);
		client.GetAsync(null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(4, document)));
		client.GetAsync(4, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotModified<ParkingSessionDocument>()));
		_ = await resource.GetAsync();
		clock.Advance(ResourceMemory.FreshFor + TimeSpan.FromSeconds(1));

		var result = await resource.GetAsync();

		result.Value.Car!.Time.Should().Be(Start);
		await client.Received(1).GetAsync(4, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a read that is still waiting for the server does not overwrite a change made meanwhile: the change waits for the read and
	/// is applied after it.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetAsync_ChangeWhileTheReadWaits_ShouldKeepTheNewerChange()
	{
		var answer = new TaskCompletionSource<Result<ResourceRead<ParkingSessionDocument>>>();
		var older = new ParkingSessionDocument(Start.AddHours(-2), 50.84, 4.35, null, null, null, null);
		client.GetAsync(null, Arg.Any<CancellationToken>()).Returns(_ => answer.Task);
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(5)));
		var read = resource.GetAsync();
		var change = resource.ChangeAsync(Car(Start));

		answer.SetResult(Result.Success(ResourceReads.Found(4, older)));
		_ = await read;
		await change;

		resource.Pending.Should().Be(PendingWrite.None);
		(await resource.GetAsync()).Value.Car!.Time.Should().Be(Start);
		await client.Received(1).PutAsync(Arg.Is<ParkingSessionDocument>(document => document.ParkedAt == Start), 4, Arg.Any<CancellationToken>());
	}
	#endregion

	#region Car Park Tests
	/// <summary>
	/// Verifies that a car park is told to the server without a confirmed space and is read back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChangeAsync_CarPark_ShouldKeepItAndNeverConfirmASpace()
	{
		ParkingSessionDocument? sent = null;
		client.PutAsync(Arg.Do<ParkingSessionDocument>(document => sent = document), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));

		await resource.ChangeAsync(Car(Start) with { SpaceConfirmed = true, PlaceKind = ParkingPlaceKind.CarParkConfirmed });

		sent!.PlaceKind.Should().Be("CarParkConfirmed");
		sent.SpaceConfirmed.Should().BeFalse();
		resource.Forget();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(1, sent)));
		(await resource.GetAsync()).Value.Car!.PlaceKind.Should().Be(ParkingPlaceKind.CarParkConfirmed);
	}

	/// <summary>
	/// Verifies that a code of a later version reads as the street, where the rules are shown.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAsync_UnknownPlaceKind_ShouldReadAsStreet()
	{
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(1, new ParkingSessionDocument(Start, 50.85, 4.35, null, null, null, null, PlaceKind: "Boat"))));

		(await resource.GetAsync()).Value.Car!.PlaceKind.Should().Be(ParkingPlaceKind.Street);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		resource.Dispose();
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds a car.
	/// </summary>
	/// <param name="time">When it was parked.</param>
	/// <returns>The car.</returns>
	private static ParkedCar Car(DateTimeOffset time) => new(new GeoPoint(50.84, 4.35), time, "Allowed", "Rue");
	#endregion
}
