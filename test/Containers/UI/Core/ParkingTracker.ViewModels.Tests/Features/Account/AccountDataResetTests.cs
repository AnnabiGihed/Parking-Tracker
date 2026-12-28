using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Account;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AccountDataReset"/> (ADR-0043): a reload tells the stores to forget the account and reads the screens
///              again, forgetting the account also cancels the alarms, and a failed alarm cancel is logged without stopping the reload.
/// </summary>
public sealed class AccountDataResetTests : IDisposable
{
	#region Test Infrastructure
	/// <summary>
	/// The fixture that holds the real view models and the reset under test.
	/// </summary>
	private readonly UiFixture ui = new();

	/// <inheritdoc />
	public void Dispose() => ui.Dispose();
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that a reload raises the notice and reads the places again, without touching the alarms.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReloadAsync_ShouldRaiseTheNoticeAndReadThePlacesAgain()
	{
		var notices = 0;
		ui.ResetNotice.DataReset += (_, _) => notices++;
		ui.PlacesStore.ClearReceivedCalls();

		await ui.Reset.ReloadAsync();

		notices.Should().Be(1);
		await ui.PlacesStore.Received().GetPlacesAsync(Arg.Any<CancellationToken>());
		await ui.Alarms.DidNotReceive().CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that forgetting the account cancels the alarms and then reloads.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ForgetAccountAsync_ShouldCancelTheAlarmsAndReload()
	{
		var notices = 0;
		ui.ResetNotice.DataReset += (_, _) => notices++;

		await ui.Reset.ForgetAccountAsync();

		await ui.Alarms.Received(1).CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
		notices.Should().Be(1);
	}

	/// <summary>
	/// Verifies that forgetting the account removes the alerts before the paid hours through the planner, so that a refresh that
	/// still runs for the old account schedules nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ForgetAccountAsync_ShouldCancelThePaidHoursAlertsBeforeReloading()
	{
		await ui.Reset.ForgetAccountAsync();

		Received.InOrder(() =>
		{
			_ = ui.Planner.CancelAsync(Arg.Any<CancellationToken>());
			_ = ui.Planner.RefreshAsync(Arg.Any<CancellationToken>());
		});
	}

	/// <summary>
	/// Verifies that an alarm cancel that fails does not stop the reload and does not throw.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ForgetAccountAsync_WhenTheAlarmsCannotBeCancelled_ShouldStillReload()
	{
		ui.Alarms.CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("alarm service"));
		var notices = 0;
		ui.ResetNotice.DataReset += (_, _) => notices++;

		var forget = () => ui.Reset.ForgetAccountAsync();

		await forget.Should().NotThrowAsync();
		notices.Should().Be(1);
	}

	/// <summary>
	/// Verifies that a cancel by the caller is not swallowed as an alarm failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ForgetAccountAsync_WhenTheCallerCancels_ShouldThrow()
	{
		ui.Alarms.CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>()).ThrowsAsync(new OperationCanceledException());

		var forget = () => ui.Reset.ForgetAccountAsync();

		await forget.Should().ThrowAsync<OperationCanceledException>();
	}
	#endregion
}
