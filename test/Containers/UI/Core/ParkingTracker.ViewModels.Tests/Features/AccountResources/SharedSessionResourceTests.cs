using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.AccountResources;
using ParkingTracker.ViewModels.Features.CarSharing;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests that the parked car of one side of a shared car is never written to the other one (ADR-0058).
/// </summary>
public sealed class SharedSessionResourceTests : IDisposable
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
	/// The scripted port of the shared car.
	/// </summary>
	private readonly ICarShareClient shareClient = Substitute.For<ICarShareClient>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(Start);

	/// <summary>
	/// Tells when the account leaves.
	/// </summary>
	private readonly AccountDataResetNotice notice = new();

	/// <summary>
	/// The side of the shared car.
	/// </summary>
	private readonly CarShareStore shares;

	/// <summary>
	/// The client configuration, loaded unless a test says otherwise.
	/// </summary>
	private readonly IClientConfigProvider config = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// The resource under test.
	/// </summary>
	private readonly SessionResource resource;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SharedSessionResourceTests"/> class.
	/// </summary>
	public SharedSessionResourceTests()
	{
		config.IsLoaded.Returns(true);
		config.Current.Returns(ClientConfigSnapshot.Default with { CarSharing = true });
		shares = new CarShareStore(shareClient, config, clock, notice);
		resource = new SessionResource(client, clock, NullLogger<SessionResource>.Instance, shares);
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Member));
	}
	#endregion

	#region Side Never Read Tests
	/// <summary>
	/// Verifies that a car or a timer written while the side was never read never reaches the shared car of the second person.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	/// <param name="learnedElsewhere">Whether the side is learned by a screen rather than by the write itself.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Flush_MadeWithoutASideThenMember_ShouldDropAndReport(bool learnedElsewhere)
	{
		await LeaveWithoutASideAsync();
		var reported = 0;
		shares.ChangeDropped += (_, _) => reported++;
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Member));
		if (learnedElsewhere)
		{
			shares.Apply(Status(CarShareRole.Member));
		}

		_ = await resource.FlushAsync();

		resource.Pending.Should().Be(PendingWrite.None);
		reported.Should().Be(1);
		shares.TakeDroppedChange().Should().BeTrue();
		shares.TakeDroppedChange().Should().BeFalse();
		await client.DidNotReceiveWithAnyArgs().PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that the write is sent as usual when the phone turns out to be the owner's or to share nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	/// <param name="role">The side learned.</param>
	[Theory]
	[InlineData(CarShareRole.Owner)]
	[InlineData(CarShareRole.None)]
	public async Task Flush_MadeWithoutASideThenNotMember_ShouldSend(CarShareRole role)
	{
		await LeaveWithoutASideAsync();
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(role));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));

		_ = await resource.FlushAsync();

		await client.ReceivedWithAnyArgs(1).PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that a phone that was told of no share while sharing was off, and that kept running until it was on again, never replaces
	/// or removes the car of the other person: the refused write makes it read its side.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	/// <param name="leaves">Whether the driver leaves rather than parks again.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RefusedWrite_SharingSwitchedOnAgain_ShouldLeaveTheSharedCarAlone(bool leaves)
	{
		config.Current.Returns(ClientConfigSnapshot.Default);
		shares.Apply(Status(CarShareRole.None));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));
		_ = await resource.ChangeAsync(Car(Start));
		client.ClearReceivedCalls();
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.DeleteAsync(Arg.Any<long>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));

		_ = leaves ? (object)await resource.LeaveAsync(Car(Start)) : await resource.ChangeAsync(Car(Start.AddHours(1)));

		shares.IsShared.Should().BeTrue();
		resource.Pending.Should().Be(PendingWrite.None);
		client.ReceivedCalls().Count(call => call.GetMethodInfo().Name is nameof(IParkingSessionClient.PutAsync) or nameof(IParkingSessionClient.DeleteAsync)).Should().Be(1);
	}

	/// <summary>
	/// Verifies that "I left" for a car that was never sent does not delete the car of the other person, although the read of that car
	/// gives a revision with which the server would refuse nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Leave_UnsentCarAndSharingSwitchedOnAgain_ShouldNotDeleteTheSharedCar()
	{
		config.Current.Returns(ClientConfigSnapshot.Default);
		shares.Apply(Status(CarShareRole.None));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceWrite>(AccountErrors.Network()));
		_ = await resource.ChangeAsync(Car(Start));
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(7, new ParkingSessionDocument(Start.AddHours(-1), 50.84, 4.35, null, null, null, null))));

		_ = await resource.LeaveAsync(Car(Start));

		shares.IsShared.Should().BeTrue();
		await client.DidNotReceiveWithAnyArgs().DeleteAsync(default);
	}

	/// <summary>
	/// Verifies that the write waits while the configuration cannot be loaded, so that the side cannot be learned.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Flush_MadeWithoutASideAndNoConfiguration_ShouldWait()
	{
		await LeaveWithoutASideAsync();
		config.IsLoaded.Returns(false);
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));

		_ = await resource.FlushAsync();

		resource.Pending.Should().Be(PendingWrite.Write);
		await config.Received().RefreshAsync(Arg.Any<CancellationToken>());
		await client.DidNotReceiveWithAnyArgs().PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that a car or a timer started while the side was never read is dropped and told once when the call itself learns that the phone is the second person's.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	/// <param name="timer">Whether a timer is started on a car rather than a car saved.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Change_OwnCallLearnsMember_ShouldSendNothing(bool timer)
	{
		if (timer)
		{
			client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(3, new ParkingSessionDocument(Start, 50.84, 4.35, null, null, null, null))));
			shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<CarShareStatus>(AccountErrors.Network()));
			_ = await resource.GetAsync();
			shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Member));
		}

		var reported = 0;
		shares.ChangeDropped += (_, _) => reported++;

		var outcome = timer ? await resource.ChangeAsync(new ParkingTimer(Start.AddHours(1), 60)) : await resource.ChangeAsync(Car(Start));

		outcome.Should().Be(CarSaveOutcome.DroppedBySharing);
		reported.Should().Be(1);
		await client.DidNotReceiveWithAnyArgs().PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that the same write is sent as usual when the phone turns out to be the owner's or to share nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	/// <param name="role">The side learned.</param>
	[Theory]
	[InlineData(CarShareRole.Owner)]
	[InlineData(CarShareRole.None)]
	public async Task Change_OwnCallLearnsNotMember_ShouldWrite(CarShareRole role)
	{
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(role));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));

		(await resource.ChangeAsync(Car(Start))).Should().Be(CarSaveOutcome.Saved);

		await client.ReceivedWithAnyArgs(1).PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that another reader learning the side while the write is on its way ends it, when it did not arrive.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Change_AnotherReaderLearnsMemberWhileSending_ShouldDrop()
	{
		config.Current.Returns(ClientConfigSnapshot.Default);
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(_ =>
		{
			shares.Apply(Status(CarShareRole.Member));
			return Result.Failure<ResourceWrite>(AccountErrors.Network());
		});

		(await resource.ChangeAsync(Car(Start))).Should().Be(CarSaveOutcome.DroppedBySharing);

		resource.Pending.Should().Be(PendingWrite.None);
	}

	/// <summary>
	/// Verifies that an "I left" started while the side was never read removes nothing on a phone that turns out to be the second person, whether its own delete or an earlier waiting write finds that out.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	/// <param name="waiting">Whether a write was already waiting.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Leave_SideNeverReadThenMember_ShouldSayAlreadyGone(bool waiting)
	{
		if (waiting)
		{
			await LeaveWithoutASideAsync();
			shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Member));
		}

		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(3, new ParkingSessionDocument(Start, 50.84, 4.35, null, null, null, null))));
		client.DeleteAsync(Arg.Any<long>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(4)));

		(await resource.LeaveAsync(Car(Start))).Should().Be(CarLeaveOutcome.AlreadyGone);

		await client.DidNotReceiveWithAnyArgs().DeleteAsync(default);
	}

	/// <summary>
	/// Verifies that an "I left" that waited while the side was learned says "already gone", not that a newer car of the other person was kept.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Leave_MemberLearnedWhileWaiting_ShouldSayAlreadyGone()
	{
		var read = new TaskCompletionSource<Result<ResourceRead<ParkingSessionDocument>>>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(read.Task);
		var reading = resource.GetAsync();
		var leaving = resource.LeaveAsync(Car(Start));

		shares.Apply(Status(CarShareRole.Member));
		read.SetResult(Result.Success(ResourceReads.Found(3, new ParkingSessionDocument(Start.AddMinutes(5), 50.84, 4.35, null, null, null, null))));
		_ = await reading;

		(await leaving).Should().Be(CarLeaveOutcome.AlreadyGone);
		await client.DidNotReceiveWithAnyArgs().DeleteAsync(default);
	}

	/// <summary>
	/// Verifies that while the side cannot be read a save waits and is held like any save without a connection.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Change_SideUnreadableAndSharingOn_ShouldWaitAsWithoutAConnection()
	{
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<CarShareStatus>(AccountErrors.Network()));

		(await resource.ChangeAsync(Car(Start))).Should().Be(CarSaveOutcome.Saved);

		resource.Pending.Should().Be(PendingWrite.Write);
		(await resource.GetAsync()).Value.Car.Should().NotBeNull();
		(await resource.GetSavedCarTimeAsync()).Should().BeNull();
		await client.DidNotReceiveWithAnyArgs().PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that an "I left" made while the side was never read is dropped without a word for the second person.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Flush_LeaveMadeWithoutASideThenMember_ShouldDropSilently()
	{
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<CarShareStatus>(AccountErrors.Network()));
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceRead<ParkingSessionDocument>>(AccountErrors.Network()));
		(await resource.LeaveAsync(Car(Start))).Should().Be(CarLeaveOutcome.Pending);
		var reported = 0;
		shares.ChangeDropped += (_, _) => reported++;
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Member));
		client.ClearReceivedCalls();

		_ = await resource.FlushAsync();

		resource.Pending.Should().Be(PendingWrite.None);
		reported.Should().Be(0);
		await client.DidNotReceiveWithAnyArgs().DeleteAsync(default);
		await client.DidNotReceiveWithAnyArgs().GetAsync(null);
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that a write still pending when the account joins or leaves another person's car is never sent afterwards.
	/// </summary>
	/// <param name="before">The side when the write was made.</param>
	/// <param name="after">The side afterwards.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(CarShareRole.None, CarShareRole.Member)]
	[InlineData(CarShareRole.Member, CarShareRole.None)]
	public async Task Flush_AfterTheSideChanged_ShouldNotSendThePendingWrite(CarShareRole before, CarShareRole after)
	{
		shares.Apply(Status(before));
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(before));
		await LeavePendingAsync();

		shares.Apply(Status(after));
		var flushed = await resource.FlushAsync();

		flushed.Should().BeTrue();
		await client.DidNotReceiveWithAnyArgs().PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that a second person joining or leaving the account's own car keeps the waiting write.
	/// </summary>
	/// <param name="former">The former side.</param>
	/// <param name="role">The new side.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(CarShareRole.None, CarShareRole.Owner)]
	[InlineData(CarShareRole.Owner, CarShareRole.None)]
	public async Task Flush_OwnCarSharedOrNot_ShouldStillSendThePendingWrite(CarShareRole former, CarShareRole role)
	{
		shares.Apply(Status(former));
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(role));
		await LeavePendingAsync();
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));

		shares.Apply(Status(role));
		_ = await resource.FlushAsync();

		await client.ReceivedWithAnyArgs(1).PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that a car that waited to be written and is dropped by a swap is reported once.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Swap_WithAPendingWrite_ShouldReportTheLoss()
	{
		shares.Apply(Status(CarShareRole.Member));
		await LeavePendingAsync();
		var reported = 0;
		shares.ChangeDropped += (_, _) => reported++;

		shares.Apply(Status(CarShareRole.None));

		reported.Should().Be(1);
	}

	/// <summary>
	/// Verifies that a write that was on its way during a swap is reported only when the server did not take it.
	/// </summary>
	/// <param name="reached">Whether the server took the write.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Change_SwapWhileSending_ShouldSayWhetherItWasSaved(bool reached)
	{
		shares.Apply(Status(CarShareRole.Member));
		var answer = new TaskCompletionSource<Result<ResourceWrite>>();
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(answer.Task);
		var reported = 0;
		shares.ChangeDropped += (_, _) => reported++;
		var saving = resource.ChangeAsync(Car(Start));

		shares.Apply(Status(CarShareRole.None));
		answer.SetResult(reached ? Result.Success(ResourceWrite.Saved(1)) : Result.Failure<ResourceWrite>(AccountErrors.Network()));

		(await saving).Should().Be(reached ? CarSaveOutcome.Saved : CarSaveOutcome.DroppedBySharing);
		reported.Should().Be(reached ? 0 : 1);
	}

	/// <summary>
	/// Verifies that a server car read after a refusal is not taken over when the car of the account changed meanwhile.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Change_SwapWhileResolvingARefusal_ShouldNotAdoptTheAnswer()
	{
		shares.Apply(Status(CarShareRole.Member));
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Member));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		var theirs = new TaskCompletionSource<Result<ResourceRead<ParkingSessionDocument>>>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(theirs.Task);
		var saving = resource.ChangeAsync(Car(Start));

		shares.Apply(Status(CarShareRole.None));
		theirs.SetResult(Result.Success(ResourceReads.Found(3, new ParkingSessionDocument(Start.AddMinutes(5), 50.84, 4.35, null, null, null, null))));
		var outcome = await saving;

		outcome.Should().Be(CarSaveOutcome.DroppedBySharing);
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));
		(await resource.GetAsync()).Value.Car.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a write whose send was cancelled is still reported as lost by a later swap.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Change_CancelledSendThenSwap_ShouldReportTheLoss()
	{
		shares.Apply(Status(CarShareRole.Member));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Task.FromCanceled<Result<ResourceWrite>>(new CancellationToken(canceled: true)));
		var reported = 0;
		shares.ChangeDropped += (_, _) => reported++;
		var saving = () => resource.ChangeAsync(Car(Start));
		await saving.Should().ThrowAsync<OperationCanceledException>();

		shares.Apply(Status(CarShareRole.None));

		reported.Should().Be(1);
	}

	/// <summary>
	/// Verifies that a car or a timer changed while the gate was held by the flush that found a swap is not written, and that the driver is told once.
	/// </summary>
	/// <param name="timer">Whether the timer is changed rather than the car saved.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Change_WaitingBehindTheFlushThatFindsTheSwap_ShouldWriteNothing(bool timer)
	{
		shares.Apply(Status(CarShareRole.Member));
		await LeavePendingAsync();
		var side = new TaskCompletionSource<Result<CarShareStatus>>();
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(side.Task);
		var reported = 0;
		shares.ChangeDropped += (_, _) => reported++;
		var flushing = resource.FlushAsync();
		var waiting = timer ? resource.ChangeAsync(new ParkingTimer(Start.AddHours(1), 60)) : resource.ChangeAsync(Car(Start.AddMinutes(1)));

		side.SetResult(Status(CarShareRole.None));
		_ = await flushing;

		(await waiting).Should().Be(CarSaveOutcome.DroppedBySharing);
		reported.Should().Be(1);
		await client.DidNotReceiveWithAnyArgs().PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that a change that waited while the account signed out is not reported as lost to sharing.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Change_WaitingWhileSigningOut_ShouldNotBlameSharing()
	{
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Owner));
		var read = new TaskCompletionSource<Result<ResourceRead<ParkingSessionDocument>>>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(read.Task);
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));
		var reported = 0;
		shares.ChangeDropped += (_, _) => reported++;
		var reading = resource.GetAsync();
		var waiting = resource.ChangeAsync(Car(Start));

		resource.Forget();
		read.SetResult(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));
		_ = await reading;

		(await waiting).Should().Be(CarSaveOutcome.Saved);
		reported.Should().Be(0);
	}

	/// <summary>
	/// Verifies that a disposed resource no longer follows the shared car.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Dispose_WithAPendingWrite_ShouldStopFollowingTheSharedCar()
	{
		shares.Apply(Status(CarShareRole.Member));
		await LeavePendingAsync();
		resource.Dispose();

		shares.Apply(Status(CarShareRole.None));

		resource.Pending.Should().Be(PendingWrite.Write);
	}

	/// <summary>
	/// Verifies that a waiting write first reads the side, and is dropped when the other person ended the share meanwhile.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Flush_ShareEndedMeanwhile_ShouldReadTheSideAndDropTheWrite()
	{
		shares.Apply(Status(CarShareRole.Member));
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Member));
		await LeavePendingAsync();
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.None));

		_ = await resource.FlushAsync();

		resource.Pending.Should().Be(PendingWrite.None);
		await client.DidNotReceiveWithAnyArgs().PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that a refused write reads the side, and that a share ended by the other person drops it instead of writing it to the own car.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Change_RefusedBecauseTheShareEnded_ShouldNotWriteAgain()
	{
		shares.Apply(Status(CarShareRole.Member));
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Member), Status(CarShareRole.None));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale), Result.Success(ResourceWrite.Saved(2)));

		await resource.ChangeAsync(Car(Start));

		resource.Pending.Should().Be(PendingWrite.None);
		await client.ReceivedWithAnyArgs(1).PutAsync(null!, null);
		await client.DidNotReceiveWithAnyArgs().GetAsync(null);
	}

	/// <summary>
	/// Verifies that nothing is written while the side cannot be read.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Flush_SideUnreadable_ShouldKeepTheWriteWaiting()
	{
		shares.Apply(Status(CarShareRole.Member));
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<CarShareStatus>(AccountErrors.Network()));
		clock.Advance(ResourceMemory.FreshFor + TimeSpan.FromSeconds(1));

		await resource.ChangeAsync(Car(Start));

		resource.Pending.Should().Be(PendingWrite.Write);
		await client.DidNotReceiveWithAnyArgs().PutAsync(null!, null);
	}

	/// <summary>
	/// Verifies that a car read for the former side is not kept: it is read again.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Get_SideChangedWhileReading_ShouldReadAgain()
	{
		shares.Apply(Status(CarShareRole.Member));
		var former = new TaskCompletionSource<Result<ResourceRead<ParkingSessionDocument>>>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(_ => former.Task, _ => Task.FromResult(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>())));
		var reading = resource.GetAsync();

		shares.Apply(Status(CarShareRole.None));
		former.SetResult(Result.Success(ResourceReads.Found(3, new ParkingSessionDocument(Start, 50.84, 4.35, null, null, null, null))));

		(await reading).Value.Car.Should().BeNull();
	}

	/// <summary>
	/// Verifies that "I left" removes nothing when the share ends while it is being sent.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Leave_ShareEndedWhileDeleting_ShouldNotRemoveTheOtherCar()
	{
		shares.Apply(Status(CarShareRole.Member));
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Member), Status(CarShareRole.None));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(4)));
		await resource.ChangeAsync(Car(Start));
		client.DeleteAsync(4, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));

		var outcome = await resource.LeaveAsync(Car(Start));

		outcome.Should().Be(CarLeaveOutcome.AlreadyGone);
		await client.ReceivedWithAnyArgs(1).DeleteAsync(default);
	}

	/// <summary>
	/// Verifies that "I left" that waited behind the flush that found a swap leaves the car of the other side alone.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Leave_WaitingBehindTheFlushThatFindsTheSwap_ShouldNotRemoveTheOtherCar()
	{
		shares.Apply(Status(CarShareRole.Member));
		await LeavePendingAsync();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(3, new ParkingSessionDocument(Start, 50.84, 4.35, null, null, null, null))));
		client.DeleteAsync(Arg.Any<long>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(4)));
		var side = new TaskCompletionSource<Result<CarShareStatus>>();
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(side.Task);
		var flushing = resource.FlushAsync();
		var leaving = resource.LeaveAsync(Car(Start));

		side.SetResult(Status(CarShareRole.None));
		_ = await flushing;

		(await leaving).Should().Be(CarLeaveOutcome.AlreadyGone);
		await client.DidNotReceiveWithAnyArgs().DeleteAsync(default);
	}

	/// <summary>
	/// Verifies that "I left" still removes the car on the server when the write that waited before it is refused for good.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Leave_AfterARefusedWrite_ShouldStillRemoveTheCarOnTheServer()
	{
		shares.Apply(Status(CarShareRole.Member));
		await LeavePendingAsync();
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Rejected(400)));
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(3, new ParkingSessionDocument(Start, 50.84, 4.35, null, null, null, null))));
		client.DeleteAsync(3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(4)));

		var outcome = await resource.LeaveAsync(Car(Start));

		outcome.Should().Be(CarLeaveOutcome.Removed);
		await client.Received(1).DeleteAsync(3, Arg.Any<CancellationToken>());
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		resource.Dispose();
		shares.Dispose();
		GC.SuppressFinalize(this);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a status of one side.
	/// </summary>
	/// <param name="role">The side.</param>
	/// <returns>The status.</returns>
	private static CarShareStatus Status(CarShareRole role) => new(role, role == CarShareRole.None ? null : new DateOnly(2026, 12, 1), null, role == CarShareRole.None ? null : "share");

	/// <summary>
	/// Builds a car.
	/// </summary>
	/// <param name="time">When it was parked.</param>
	/// <returns>The car.</returns>
	private static ParkedCar Car(DateTimeOffset time) => new(new GeoPoint(50.84, 4.35), time, "Allowed", "Rue");

	/// <summary>
	/// Saves a car while the side cannot be read, as a phone that started offline does.
	/// </summary>
	/// <returns>A task that completes when the car is pending.</returns>
	private async Task LeaveWithoutASideAsync()
	{
		shareClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<CarShareStatus>(AccountErrors.Network()));
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceWrite>(AccountErrors.Network()));
		await resource.ChangeAsync(Car(Start)).ConfigureAwait(false);
		resource.Pending.Should().Be(PendingWrite.Write);
		client.ClearReceivedCalls();
	}

	/// <summary>
	/// Saves a car without a connection, so that the write waits.
	/// </summary>
	/// <returns>A task that completes when the car is pending.</returns>
	private async Task LeavePendingAsync()
	{
		client.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceWrite>(AccountErrors.Network()));
		await resource.ChangeAsync(Car(Start)).ConfigureAwait(false);
		resource.Pending.Should().Be(PendingWrite.Write);
		client.ClearReceivedCalls();
	}
	#endregion
}
