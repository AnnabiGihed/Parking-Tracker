using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.ViewModels.Features.CarSharing;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests the "Shared car" section and what a change of side does to the phone (ADR-0058).
/// </summary>
public sealed class CarShareViewModelTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The view models around the one under test.
	/// </summary>
	private readonly UiFixture ui = new();

	/// <summary>
	/// The scripted port of the shared car.
	/// </summary>
	private readonly ICarShareClient client = Substitute.For<ICarShareClient>();

	/// <summary>
	/// The side of the shared car.
	/// </summary>
	private readonly CarShareStore store;

	/// <summary>
	/// What happens when the side changes.
	/// </summary>
	private readonly CarShareRoleChange change;

	/// <summary>
	/// The view model under test.
	/// </summary>
	private readonly CarShareViewModel sharing;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShareViewModelTests"/> class.
	/// </summary>
	public CarShareViewModelTests()
	{
		var config = Substitute.For<IClientConfigProvider>();
		config.Current.Returns(ClientConfigSnapshot.Default with { CarSharing = true });
		client.GetAsync(Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.None));
		client.StopAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		ui.Flusher.FlushAsync(Arg.Any<CancellationToken>()).Returns(true);
		store = new CarShareStore(client, config, ui.Clock, ui.ResetNotice);
		change = new CarShareRoleChange(store, ui.Alarms, ui.Planner, new TimerRestorer(ui.Settings, ui.Alarms, ui.Clock), ui.Widget, NullLogger<CarShareRoleChange>.Instance);
		sharing = new CarShareViewModel(store, client, ui.Settings, ui.Flusher, ui.Alarms, ui.Planner, ui.Widget, ui.Car, ui.Clock, ui.ResetNotice);
		store.Apply(Status(CarShareRole.None));
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the code is shown until it expires and then leaves memory.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Share_UntilExpiry_ShouldShowTheCodeAndThenDropIt()
	{
		AnswerCode();

		await sharing.ShareAsync();
		var shown = sharing.Code;
		ui.Clock.Advance(TimeSpan.FromMinutes(15));

		shown.Should().Be("ABCD-EFGH");
		sharing.Code.Should().BeNull();
		sharing.ErrorText.Should().Be(CarShareTexts.CodeExpired);
	}

	/// <summary>
	/// Verifies that the code leaves memory when the screen closes, on sign-out and when somebody joined.
	/// </summary>
	/// <param name="why">What makes the code useless.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData("screen")]
	[InlineData("signout")]
	[InlineData("joined")]
	public async Task Share_WhenNoLongerNeeded_ShouldDropTheCode(string why)
	{
		AnswerCode();
		await sharing.ShareAsync();

		switch (why)
		{
			case "screen":
				sharing.LeaveScreen();
				break;
			case "signout":
				ui.ResetNotice.Raise();
				break;
			default:
				store.Apply(Status(CarShareRole.Owner));
				break;
		}

		sharing.Code.Should().BeNull();
	}

	/// <summary>
	/// Verifies that joining removes the reminders of the own car, forgets what was held and plans again.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Join_Accepted_ShouldReplaceTheReminders()
	{
		client.JoinAsync("abcd-efgh", Arg.Any<CancellationToken>()).Returns(Status(CarShareRole.Member));

		await JoinAsync();
		await change.Completion;

		sharing.Role.Should().Be(CarShareRole.Member);
		sharing.IsOpen.Should().BeFalse();
		await ui.Alarms.Received().CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
		await ui.Planner.Received().CancelAsync(Arg.Any<CancellationToken>());
		await ui.Planner.Received().RefreshAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that stopping, and an end found by a read, replace the reminders too.
	/// </summary>
	/// <param name="byTheOther">Whether the other person ended the share.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Stop_EitherWay_ShouldReplaceTheReminders(bool byTheOther)
	{
		store.Apply(Status(CarShareRole.Member));
		await change.Completion;
		ui.Alarms.ClearReceivedCalls();

		if (byTheOther)
		{
			_ = await store.RefreshAsync(force: true);
		}
		else
		{
			sharing.AskStop();
			await sharing.ConfirmStopAsync();
		}

		await change.Completion;

		sharing.Role.Should().Be(CarShareRole.None);
		await ui.Alarms.Received().CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a car still saved is cleared only after a second confirmation, and the code is then sent again.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Join_CarStillSaved_ShouldAskBeforeClearing()
	{
		var own = SaveOwnCar();
		ui.Settings.LeaveCarAsync(own).Returns(CarLeaveOutcome.Removed);
		client.JoinAsync("abcd-efgh", Arg.Any<CancellationToken>()).Returns(Failure(CarShareFailures.CarStillSaved), Status(CarShareRole.Member));

		await JoinAsync();
		var asked = sharing.Step;
		await ui.Settings.DidNotReceiveWithAnyArgs().LeaveCarAsync(null!);
		await sharing.ClearCarAndJoinAsync();

		asked.Should().Be(CarShareStep.ConfirmClearCar);
		await ui.Settings.Received(1).LeaveCarAsync(own);
		await client.Received(2).JoinAsync("abcd-efgh", Arg.Any<CancellationToken>());
		sharing.Role.Should().Be(CarShareRole.Member);
	}

	/// <summary>
	/// Verifies that a join that fails after the own car was cleared says that the car is no longer saved.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Join_FailsAfterClearing_ShouldSayTheCarIsGone()
	{
		var own = SaveOwnCar();
		ui.Settings.LeaveCarAsync(own).Returns(CarLeaveOutcome.Removed);
		client.JoinAsync("abcd-efgh", Arg.Any<CancellationToken>()).Returns(Failure(CarShareFailures.CarStillSaved), Failure(CarShareFailures.CodeInvalid));

		await JoinAsync();
		await sharing.ClearCarAndJoinAsync();

		sharing.ErrorText.Should().Be(ResourceText.Format(CarShareTexts.ClearedNotJoined, CarShareTexts.CodeInvalid));
	}

	/// <summary>
	/// Verifies that joining does not go on while the own car could not be cleared.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Join_ClearingPending_ShouldNotSendTheCodeAgain()
	{
		var own = SaveOwnCar();
		ui.Settings.LeaveCarAsync(own).Returns(CarLeaveOutcome.Pending);
		client.JoinAsync("abcd-efgh", Arg.Any<CancellationToken>()).Returns(Failure(CarShareFailures.CarStillSaved));

		await JoinAsync();
		await sharing.ClearCarAndJoinAsync();

		sharing.ErrorText.Should().Be(CarShareTexts.ClearPending);
		await client.ReceivedWithAnyArgs(1).JoinAsync(null!);
	}

	/// <summary>
	/// Verifies that a code or a failure that arrives after the screen was left is neither shown nor kept.
	/// </summary>
	/// <param name="refused">Whether the server refused.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Share_AnsweredAfterLeaving_ShouldKeepNothing(bool refused)
	{
		var answer = new TaskCompletionSource<Result<CarShareCode>>();
		client.CreateCodeAsync(Arg.Any<CancellationToken>()).Returns(answer.Task);
		var asking = sharing.ShareAsync();

		sharing.LeaveScreen();
		answer.SetResult(refused ? Result.Failure<CarShareCode>(AccountErrors.Network()) : new CarShareCode("ABCD-EFGH", ui.Clock.GetUtcNow().AddMinutes(15)));
		await asking;

		sharing.Code.Should().BeNull();
		sharing.ErrorText.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failed stop says nothing on a screen that was left meanwhile.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Stop_FailedAfterLeaving_ShouldShowNoMessage()
	{
		store.Apply(Status(CarShareRole.Owner));
		var answer = new TaskCompletionSource<Result>();
		client.StopAsync(Arg.Any<CancellationToken>()).Returns(answer.Task);
		sharing.AskStop();
		var stopping = sharing.ConfirmStopAsync();

		sharing.LeaveScreen();
		answer.SetResult(Result.Failure(AccountErrors.Network()));
		await stopping;

		sharing.ErrorText.Should().BeEmpty();
		sharing.IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a screen left while the code is being checked does not ask to clear the car afterwards.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Join_ScreenLeftWhileSending_ShouldOpenNoSheetAfterwards()
	{
		var answer = new TaskCompletionSource<Result<CarShareStatus>>();
		client.JoinAsync("abcd-efgh", Arg.Any<CancellationToken>()).Returns(answer.Task);
		var joining = JoinAsync();

		sharing.LeaveScreen();
		answer.SetResult(Failure(CarShareFailures.CarStillSaved));
		await joining;

		sharing.Step.Should().Be(CarShareStep.None);
	}

	/// <summary>
	/// Verifies that each failure has its own message.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Share_Refused_ShouldSayWhy()
	{
		string[] codes =
		[
			AccountErrors.NetworkCode, AccountErrors.NotSignedInCode, CarShareFailures.CodeInvalid, CarShareFailures.OwnCode, CarShareFailures.AlreadyShared,
			CarShareFailures.MemberCannotShare, CarShareFailures.AlreadyMember, CarShareFailures.OwnerCannotJoin, CarShareFailures.SwitchedOff,
			CarShareFailures.TooManyRequests, CarShareFailures.Unavailable, "Account.Server",
		];
		var messages = new List<string>();
		foreach (var code in codes)
		{
			client.CreateCodeAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<CarShareCode>(new Error(code, string.Empty)));
			await sharing.ShareAsync();
			messages.Add(sharing.ErrorText);
		}

		messages.Should().OnlyHaveUniqueItems().And.NotContain(string.Empty);
	}

	/// <summary>
	/// Verifies that the buttons are locked while a request runs and that an answer after sign-out is ignored.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Share_AnsweredAfterSignOut_ShouldShowNothing()
	{
		var answer = new TaskCompletionSource<Result<CarShareCode>>();
		client.CreateCodeAsync(Arg.Any<CancellationToken>()).Returns(answer.Task);
		var first = sharing.ShareAsync();
		var second = sharing.ShareAsync();
		var busy = sharing.IsBusy;

		ui.ResetNotice.Raise();
		answer.SetResult(new CarShareCode("ABCD-EFGH", ui.Clock.GetUtcNow().AddMinutes(15)));
		await Task.WhenAll(first, second);

		busy.Should().BeTrue();
		sharing.Code.Should().BeNull();
		sharing.ErrorText.Should().BeEmpty();
		await client.ReceivedWithAnyArgs(1).CreateCodeAsync();
	}

	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		sharing.Dispose();
		change.Dispose();
		store.Dispose();
		ui.Dispose();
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
	/// Builds a refusal of a join.
	/// </summary>
	/// <param name="code">The code of the refusal.</param>
	/// <returns>The failure.</returns>
	private static Result<CarShareStatus> Failure(string code) => Result.Failure<CarShareStatus>(new Error(code, string.Empty));

	/// <summary>
	/// Makes the server give a code for 15 minutes.
	/// </summary>
	private void AnswerCode()
	{
		client.CreateCodeAsync(Arg.Any<CancellationToken>()).Returns(new CarShareCode("ABCD-EFGH", ui.Clock.GetUtcNow().AddMinutes(15)));
	}

	/// <summary>
	/// Saves a car of the account's own.
	/// </summary>
	/// <returns>The car.</returns>
	private ParkedCar SaveOwnCar()
	{
		var own = new ParkedCar(UiFixture.Here, UiFixture.Start, "Allowed", string.Empty);
		ui.Settings.GetCarAsync().Returns(own);
		return own;
	}

	/// <summary>
	/// Types a code and confirms joining.
	/// </summary>
	/// <returns>A task that completes when the server answered.</returns>
	private Task JoinAsync()
	{
		sharing.OpenJoin();
		sharing.SubmitCode(" abcd-efgh ");
		return sharing.ConfirmJoinAsync();
	}
	#endregion
}
