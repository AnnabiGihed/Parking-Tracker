using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Shared.Features.Car.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shared;
using Radzen.Blazor;

namespace ParkingTracker.Shared.Tests.Features.Car.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the timer sheet of the Car tab, built from Radzen components and shown through the bridge: the presets,
///              the minutes, Start (which schedules the reminders, saves the timer and closes the sheet) and Stop, which appears only while
///              a timer runs, and the closing of the sheet by the view model, the back button and the close button. The timer tests of the
///              old car dialog moved here.
/// </summary>
public sealed class TimerSheetTests : UiTestContext
{
	#region Timer Tests
	/// <summary>
	/// Verifies that a preset fills the minutes, Start schedules the two reminders, saves the timer and closes the sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_PresetOneHour_ShouldScheduleSaveAndClose()
	{
		var cut = await OpenAsync();
		cut.FindAll("#timerStop").Should().BeEmpty();

		await cut.Find("[data-min='60']").ClickAsync();
		cut.Find("[data-min='60']").ClassList.Should().Contain("on");
		cut.Find("[data-min='120']").ClassList.Should().NotContain("on");
		await cut.Find("#timerStart").ClickAsync();

		_ = Alarms.Received(1).ScheduleAsync(Arg.Is<IReadOnlyList<TimerReminder>>(plan => plan.Count == 2), Arg.Any<CancellationToken>());
		_ = Settings.Received(1).SaveTimerAsync(new ParkingTimer(Start.AddMinutes(60), 60));
		await cut.WaitForAssertionAsync(() => cut.FindAll("#timerForm").Should().BeEmpty());
		Resolve<CarViewModel>().IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the sheet offers the four presets in a group the emulator test and the user can find.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_Open_ShouldOfferTheFourPresets()
	{
		var cut = await OpenAsync();

		cut.FindAll("#timerPresets [data-min]").Select(button => button.GetAttribute("data-min")).Should().Equal("30", "60", "120", "180");
	}

	/// <summary>
	/// Verifies that typed minutes are used by the timer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_TypedMinutes_ShouldUseThem()
	{
		var cut = await OpenAsync();

		await cut.InvokeAsync(() => cut.FindComponent<RadzenNumeric<int?>>().Instance.ValueChanged.InvokeAsync(45));
		await cut.Find("#timerStart").ClickAsync();

		_ = Settings.Received(1).SaveTimerAsync(new ParkingTimer(Start.AddMinutes(45), 45));
	}

	/// <summary>
	/// Verifies that an emptied minutes field is raised to the minimum of the timer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_EmptyMinutes_ShouldUseTheMinimum()
	{
		var cut = await OpenAsync();

		await cut.InvokeAsync(() => cut.FindComponent<RadzenNumeric<int?>>().Instance.ValueChanged.InvokeAsync(null));
		await cut.Find("#timerStart").ClickAsync();

		_ = Settings.Received(1).SaveTimerAsync(new ParkingTimer(Start.AddMinutes(5), 5));
	}

	/// <summary>
	/// Verifies that a refused timer leaves the sheet open, so that the reason in the toast can be read and the length changed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_NotificationsRefused_ShouldKeepTheSheetOpen()
	{
		Notifier.RequestPermissionAsync(Arg.Any<CancellationToken>()).Returns(false);
		var cut = await OpenAsync();

		await cut.Find("#timerStart").ClickAsync();

		Resolve<CarViewModel>().IsOpen.Should().BeTrue();
		cut.FindAll("#timerForm").Should().ContainSingle();
		Resolve<ToastViewModel>().Message.Should().Be("Allow notifications for the reminder.");
	}

	/// <summary>
	/// Verifies that Stop is offered only while a timer runs, cancels the reminders and closes the sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Stop_RunningTimer_ShouldCancelAndClose()
	{
		var host = Render<RadzenDialog>();
		Render<TimerSheet>();
		await host.InvokeAsync(() => Resolve<CarViewModel>().ApplyTimerAsync(new ParkingTimer(Start.AddMinutes(30), 30)));
		await host.InvokeAsync(() => Resolve<CarViewModel>().OpenTimerSheet());
		await host.WaitForAssertionAsync(() => host.FindAll("#timerStop").Should().ContainSingle());

		await host.Find("#timerStop").ClickAsync();

		_ = Settings.Received(1).ClearTimerAsync();
		await host.WaitForAssertionAsync(() => host.FindAll("#timerForm").Should().BeEmpty());
	}
	#endregion

	#region Bridge Tests
	/// <summary>
	/// Verifies that the sheet opens as a Radzen bottom sheet with its title and closes when the view model closes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Bridge_OpenAndClose_ShouldShowAndRemoveTheSheet()
	{
		var host = RenderInDialogHost<TimerSheet>();
		host.FindAll("#timerForm").Should().BeEmpty();

		await host.InvokeAsync(() => Resolve<CarViewModel>().OpenTimerSheet());

		await host.WaitForAssertionAsync(() => host.Find(".rz-dialog-title").TextContent.Should().Be("Parking timer"));
		host.FindAll(".rz-dialog.app-sheet #timerForm").Should().HaveCount(1);
		await host.InvokeAsync(Resolve<CarViewModel>().Close);
		await host.WaitForAssertionAsync(() => host.FindAll("#timerForm").Should().BeEmpty());
	}

	/// <summary>
	/// Verifies that the back button of the phone closes the sheet through the bridge.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Bridge_BackButton_ShouldCloseTheSheet()
	{
		var host = RenderInDialogHost<TimerSheet>();
		await host.InvokeAsync(() => Resolve<CarViewModel>().OpenTimerSheet());
		await host.WaitForAssertionAsync(() => host.FindAll("#timerForm").Should().HaveCount(1));

		var closed = await host.InvokeAsync(Resolve<IBackNavigation>().TryGoBack);

		closed.Should().BeTrue();
		await host.WaitForAssertionAsync(() => host.FindAll("#timerForm").Should().BeEmpty());
		Resolve<CarViewModel>().IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a close by the user (the close button of the sheet) reaches the view model.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Bridge_CloseButton_ShouldCloseTheViewModel()
	{
		var host = RenderInDialogHost<TimerSheet>();
		await host.InvokeAsync(() => Resolve<CarViewModel>().OpenTimerSheet());
		await host.WaitForAssertionAsync(() => host.FindAll("#timerForm").Should().HaveCount(1));

		await host.Find(".rz-dialog-titlebar-close").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll("#timerForm").Should().BeEmpty());
		Resolve<CarViewModel>().IsOpen.Should().BeFalse();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Renders the dialog host and the sheet and opens the sheet.
	/// </summary>
	/// <returns>The Radzen dialog host, which holds the sheet while it is open.</returns>
	private async Task<IRenderedComponent<RadzenDialog>> OpenAsync()
	{
		var host = RenderInDialogHost<TimerSheet>();
		await host.InvokeAsync(() => Resolve<CarViewModel>().OpenTimerSheet()).ConfigureAwait(false);
		await host.WaitForAssertionAsync(() => host.FindAll("#timerForm").Should().ContainSingle()).ConfigureAwait(false);
		return host;
	}
	#endregion
}
