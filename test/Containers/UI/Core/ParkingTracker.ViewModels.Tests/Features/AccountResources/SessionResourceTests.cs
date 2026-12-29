using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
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
	public async Task LeaveAsync_AfterASave_ShouldDeleteWithTheRevision()
	{
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(3)));
		client.DeleteAsync(Arg.Any<long>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(0)));
		await resource.ChangeAsync(Car(Start));

		(await resource.LeaveAsync(Car(Start))).Should().Be(CarLeaveOutcome.Removed);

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

	#region Leaving Tests
	/// <summary>
	/// Verifies that a late "I left" keeps a car that another phone parked since, and shows it.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task LeaveAsync_ServerHoldsANewerCar_ShouldKeepIt()
	{
		await SaveAsync(revision: 3);
		client.DeleteAsync(3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		ServerHolds(Start.AddMinutes(30), revision: 5);

		var outcome = await resource.LeaveAsync(Car(Start));

		outcome.Should().Be(CarLeaveOutcome.NewerCar);
		resource.Pending.Should().Be(PendingWrite.None);
		(await resource.GetAsync()).Value.Car!.Time.Should().Be(Start.AddMinutes(30));
		await client.Received(1).DeleteAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a car that only changed its revision since is still left, together with its timer.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task LeaveAsync_SameCarOnANewRevision_ShouldDeleteIt()
	{
		await SaveAsync(revision: 3);
		client.DeleteAsync(3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.DeleteAsync(5, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(0)));
		ServerHolds(Start, revision: 5);

		var outcome = await resource.LeaveAsync(Car(Start));

		outcome.Should().Be(CarLeaveOutcome.Removed);
		(await resource.GetAsync()).Value.Should().Be(SessionState.Empty);
	}

	/// <summary>
	/// Verifies that a car that another phone removed is reported as already gone.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task LeaveAsync_RemovedElsewhere_ShouldSayAlreadyGone()
	{
		await SaveAsync(revision: 3);
		client.DeleteAsync(3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));

		(await resource.LeaveAsync(Car(Start))).Should().Be(CarLeaveOutcome.AlreadyGone);
		resource.Pending.Should().Be(PendingWrite.None);
	}

	/// <summary>
	/// Verifies that a car parked since, already held in memory, is not deleted.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task LeaveAsync_NewerCarInMemory_ShouldSendNothing()
	{
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));
		await resource.ChangeAsync(Car(Start.AddMinutes(30)));

		(await resource.LeaveAsync(Car(Start))).Should().Be(CarLeaveOutcome.NewerCar);
		await client.DidNotReceiveWithAnyArgs().DeleteAsync(default);
	}

	/// <summary>
	/// Verifies that a delete that waited for the network still keeps a car parked meanwhile from another phone.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task LeaveAsync_Offline_ShouldStayPendingAndLaterKeepANewerCar()
	{
		await SaveAsync(revision: 3);
		client.DeleteAsync(3, Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceWrite>(AccountErrors.Network()), Result.Success(ResourceWrite.Stale));
		ServerHolds(Start.AddMinutes(30), revision: 5);

		(await resource.LeaveAsync(Car(Start))).Should().Be(CarLeaveOutcome.Pending);
		var flushed = await resource.FlushAsync();

		flushed.Should().BeTrue();
		(await resource.GetAsync()).Value.Car!.Time.Should().Be(Start.AddMinutes(30));
		await client.Received(2).DeleteAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Timer Edit Tests
	/// <summary>
	/// Verifies that a timer set on an old screen does not bring back a car that was cleared on the server.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_TimerForAClearedCar_ShouldNotRestoreTheCar()
	{
		await SaveAsync(revision: 3);
		client.ClearReceivedCalls();
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), 3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));

		await resource.ChangeAsync(ParkingTimer.StartingAt(60, Start));

		resource.Pending.Should().Be(PendingWrite.None);
		(await resource.GetAsync()).Value.Should().Be(SessionState.Empty);
		await client.Received(1).PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a timer change goes on the server's copy of the same parking, keeping what another phone changed of the car.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_TimerForTheSameCar_ShouldKeepTheServersCar()
	{
		await SaveAsync(revision: 3);
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), 3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), 5, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(6)));
		ServerHolds(Start, revision: 5);

		await resource.ChangeAsync(ParkingTimer.StartingAt(60, Start));

		await client.Received(1).PutAsync(Arg.Is<ParkingSessionDocument>(document => document.Latitude > 50.89 && document.Timer != null), 5, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a timer change for a parking that the server replaced by another, even an older one, is dropped.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_TimerForAnotherParking_ShouldTakeTheServersSession()
	{
		await SaveAsync(revision: 3);
		client.ClearReceivedCalls();
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), 3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		ServerHolds(Start.AddMinutes(-30), revision: 5);

		await resource.ChangeAsync(ParkingTimer.StartingAt(60, Start));

		var state = (await resource.GetAsync()).Value;
		state.Car!.Time.Should().Be(Start.AddMinutes(-30));
		state.Timer.Should().BeNull();
		await client.Received(1).PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Car Edit Tests
	/// <summary>
	/// Verifies that an edit of a car made on an old screen does not bring back a car that was cleared on the server.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_EditOfAClearedCar_ShouldNotRestoreTheCar()
	{
		await SaveAsync(revision: 3);
		client.ClearReceivedCalls();
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), 3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));

		await resource.ChangeAsync(Car(Start) with { SpaceConfirmed = true });

		resource.Pending.Should().Be(PendingWrite.None);
		(await resource.GetAsync()).Value.Should().Be(SessionState.Empty);
		await client.Received(1).PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an edit of a parking the server still holds is written on its new revision.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_EditOfTheSameParking_ShouldWriteOurCar()
	{
		await SaveAsync(revision: 3);
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), 3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), 5, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(6)));
		ServerHolds(Start, revision: 5);

		await resource.ChangeAsync(Car(Start) with { SpaceConfirmed = true });

		await client.Received(1).PutAsync(Arg.Is<ParkingSessionDocument>(document => document.SpaceConfirmed && document.Latitude < 50.89), 5, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a new parking is created although the car before it was cleared on the server.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_NewParkingAfterAClearElsewhere_ShouldCreateIt()
	{
		await SaveAsync(revision: 3);
		ClearedElsewhere();

		await resource.ChangeAsync(Car(Start.AddMinutes(30)));

		await client.Received(1).PutAsync(Arg.Is<ParkingSessionDocument>(document => document.ParkedAt == Start.AddMinutes(30)), null, Arg.Any<CancellationToken>());
		(await resource.GetAsync()).Value.Car!.Time.Should().Be(Start.AddMinutes(30));
	}

	/// <summary>
	/// Verifies that an undo after leaving creates the car again.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_UndoAfterLeaving_ShouldCreateTheCarAgain()
	{
		await SaveAsync(revision: 3);
		client.DeleteAsync(3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(0)));
		_ = await resource.LeaveAsync(Car(Start));
		client.ClearReceivedCalls();

		await resource.ChangeAsync(Car(Start));

		await client.Received(1).PutAsync(Arg.Any<ParkingSessionDocument>(), null, Arg.Any<CancellationToken>());
		(await resource.GetAsync()).Value.Car!.Time.Should().Be(Start);
	}

	/// <summary>
	/// Verifies that an edit of a new parking that never reached the server still creates it, although the car before it was cleared.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ChangeAsync_EditOfAPendingNewParking_ShouldStillCreateIt()
	{
		await SaveAsync(revision: 3);
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), 3, Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceWrite>(AccountErrors.Network()));
		await resource.ChangeAsync(Car(Start.AddMinutes(30)));
		ClearedElsewhere();

		await resource.ChangeAsync(Car(Start.AddMinutes(30)) with { SpaceConfirmed = true });

		resource.Pending.Should().Be(PendingWrite.None);
		await client.Received(1).PutAsync(Arg.Is<ParkingSessionDocument>(document => document.SpaceConfirmed), null, Arg.Any<CancellationToken>());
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

	/// <summary>
	/// Saves a car parked at the start, which the server keeps at the given revision.
	/// </summary>
	/// <param name="revision">The revision of the answer.</param>
	/// <returns>A task that completes when the car is saved.</returns>
	private async Task SaveAsync(long revision)
	{
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(revision)));
		await resource.ChangeAsync(Car(Start)).ConfigureAwait(false);
	}

	/// <summary>
	/// Scripts a server whose car another phone cleared: the old revision is stale, there is no session, and a create is accepted.
	/// </summary>
	private void ClearedElsewhere()
	{
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), 3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(7)));
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));
	}

	/// <summary>
	/// Scripts the session that the server holds now.
	/// </summary>
	/// <param name="parkedAt">When its car was parked.</param>
	/// <param name="revision">Its revision.</param>
	private void ServerHolds(DateTimeOffset parkedAt, long revision)
	{
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(revision, new ParkingSessionDocument(parkedAt, 50.9, 4.35, null, null, null, null))));
	}
	#endregion
}
