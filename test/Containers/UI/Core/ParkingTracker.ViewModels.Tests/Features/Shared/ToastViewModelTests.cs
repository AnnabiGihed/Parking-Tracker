using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="ToastViewModel"/>: a message shows at once and hides after its time on the fake clock; a
///              newer message restarts the time; an action runs once and is gone after the message expired.
/// </summary>
public sealed class ToastViewModelTests
{
	#region Show Tests
	/// <summary>
	/// Verifies that a message hides after 3.5 seconds.
	/// </summary>
	[Fact]
	public void Show_Message_ShouldHideAfterThreeAndAHalfSeconds()
	{
		using var ui = new UiFixture();
		ui.Toast.Show("Hello");

		ui.Toast.IsVisible.Should().BeTrue();
		ui.Clock.Advance(TimeSpan.FromMilliseconds(3499));
		ui.Toast.IsVisible.Should().BeTrue();
		ui.Clock.Advance(TimeSpan.FromMilliseconds(1));

		ui.Toast.IsVisible.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a newer message restarts the time of the older one.
	/// </summary>
	[Fact]
	public void Show_SecondMessage_ShouldRestartTheTime()
	{
		using var ui = new UiFixture();
		ui.Toast.Show("First");
		ui.Clock.Advance(TimeSpan.FromSeconds(3));
		ui.Toast.Show("Second", TimeSpan.FromSeconds(8));

		ui.Clock.Advance(TimeSpan.FromSeconds(7));

		ui.Toast.IsVisible.Should().BeTrue();
		ui.Toast.Message.Should().Be("Second");
	}
	#endregion

	#region Action Tests
	/// <summary>
	/// Verifies that a message shows its action, and that a message without one shows none.
	/// </summary>
	[Fact]
	public void Show_WithAction_ShouldExposeItUntilANewMessageWithoutOne()
	{
		using var ui = new UiFixture();

		ui.Toast.Show("Cleared", ToastViewModel.DefaultDuration, new ToastAction("Undo", () => Task.CompletedTask));
		ui.Toast.PendingAction.Should().NotBeNull();
		ui.Toast.PendingAction.Label.Should().Be("Undo");

		ui.Toast.Show("Plain");
		ui.Toast.PendingAction.Should().BeNull();
	}

	/// <summary>
	/// Verifies that running the action calls it once and hides the message.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RunAction_VisibleMessage_ShouldCallItOnceAndHide()
	{
		using var ui = new UiFixture();
		var calls = 0;
		ui.Toast.Show("Cleared", TimeSpan.FromSeconds(8), new ToastAction("Undo", () =>
		{
			calls++;
			return Task.CompletedTask;
		}));

		await ui.Toast.RunActionAsync();
		await ui.Toast.RunActionAsync();

		calls.Should().Be(1);
		ui.Toast.IsVisible.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a message without an action replaces a pending one, so that a tap on the old button cannot run it any more.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Show_WithoutAction_ShouldReplaceAPendingAction()
	{
		using var ui = new UiFixture();
		var calls = 0;
		ui.Toast.Show("Cleared", TimeSpan.FromSeconds(8), new ToastAction("Undo", () =>
		{
			calls++;
			return Task.CompletedTask;
		}));

		ui.Toast.Show("Something else");
		await ui.Toast.RunActionAsync();

		ui.Toast.PendingAction.Should().BeNull();
		calls.Should().Be(0);
	}

	/// <summary>
	/// Verifies that the action is gone once the message expired, so that a late tap does nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RunAction_AfterExpiry_ShouldDoNothing()
	{
		using var ui = new UiFixture();
		var calls = 0;
		ui.Toast.Show("Cleared", TimeSpan.FromSeconds(8), new ToastAction("Undo", () =>
		{
			calls++;
			return Task.CompletedTask;
		}));

		ui.Clock.Advance(TimeSpan.FromSeconds(8));
		await ui.Toast.RunActionAsync();

		ui.Toast.PendingAction.Should().BeNull();
		calls.Should().Be(0);
	}
	#endregion
}
