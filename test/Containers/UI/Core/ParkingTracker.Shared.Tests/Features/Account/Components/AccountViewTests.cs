using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.Shared.Features.Account.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Shared.Navigation;
using Pivot.Framework.Domain.Shared;
using ParkingTracker.ViewModels.Features.Card;
using ParkingTracker.ViewModels.Features.Navigation;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Features.Vehicles;
using Radzen.Blazor;

namespace ParkingTracker.Shared.Tests.Features.Account.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the Account tab: the rows (card, vehicle, notifications, navigation app, appearance, privacy), the card and
///              vehicle views pushed under a back header, the sync line and the Sign out and Delete account
///              rows that only a signed-in user sees, and the reuse of the existing flows (sign out, delete confirmation).
/// </summary>
public sealed class AccountViewTests : UiTestContext
{
	#region Test Infrastructure
	/// <summary>
	/// The account the API returns.
	/// </summary>
	private static readonly MeResponse Me = new(Guid.Parse("0f3c2a1b-8d4e-4f60-9a7b-123456789abc"), new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 17), 2);

	/// <summary>
	/// Renders the tab with the given session state.
	/// </summary>
	/// <param name="signedIn">Whether the phone holds a session.</param>
	/// <returns>The rendered tab.</returns>
	private async Task<IRenderedComponent<AccountView>> RenderAsync(bool signedIn)
	{
		Google.IsAvailable.Returns(true);
		Session.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns(signedIn);
		Session.GetMeAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(Me));
		Session.SignOutAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		Session.DeleteAccountAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		var cut = Render<AccountView>();
		await cut.WaitForAssertionAsync(() => cut.FindAll("#signOut").Count.Should().Be(signedIn ? 1 : 0)).ConfigureAwait(false);
		return cut;
	}
	#endregion

	#region Render Tests
	/// <summary>
	/// Verifies that the vehicle row says in words whether the saved vehicle may drive in the low-emission zone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SavedElectricVehicle_ShouldSayItsLowEmissionZoneState()
	{
		Vehicles.GetAsync(Arg.Any<CancellationToken>()).Returns(new VehicleDetails("tesla", "Model 3", 2022, FuelType.Electric, EuroNorm.Unknown, null, string.Empty));
		var cut = await RenderAsync(signedIn: true);

		await cut.InvokeAsync(() => Resolve<VehicleViewModel>().LoadAsync());

		await cut.WaitForAssertionAsync(() => cut.Find("#menuVehicle .row-note").TextContent.Should().Be("LEZ: allowed"));
		cut.Find("#menuVehicle .row-note").ClassList.Should().Contain("tone-free");
	}

	/// <summary>
	/// Verifies that signed out the tab shows the six rows and no account header or action.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SignedOut_ShouldShowOnlyTheSixRows()
	{
		var cut = await RenderAsync(signedIn: false);

		cut.FindAll("#menuCard, #menuVehicle, #menuNotifications, #menuNavigation, #menuAppearance, #menuPrivacy").Should().HaveCount(6);
		cut.FindAll("#signOut, #deleteAccount, #accountText, .account-head").Should().BeEmpty();
		cut.Find("h1").TextContent.Should().Be("Account");
	}

	/// <summary>
	/// Verifies that signed in the tab shows the account header and the destructive rows.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SignedIn_ShouldShowTheAccountAndTheDestructiveRows()
	{
		var cut = await RenderAsync(signedIn: true);

		cut.FindAll(".account-head .avatar svg").Should().ContainSingle();
		cut.FindAll("#accountText").Should().ContainSingle();
		cut.Find("#signOut").HasAttribute("disabled").Should().BeFalse();
		cut.Find("#deleteAccount").TextContent.Should().Contain("Delete account");
		cut.Find("#menuAppearance .row-sub").TextContent.Should().NotBeEmpty();
	}
	#endregion

	#region Action Tests
	/// <summary>
	/// Verifies that Sign out calls the session.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignOut_Tap_ShouldSignOut()
	{
		var cut = await RenderAsync(signedIn: true);

		await cut.Find("#signOut").ClickAsync();

		_ = Session.Received(1).SignOutAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that Delete account asks for the confirmation of the account sheet before anything is deleted.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Delete_Tap_ShouldAskForTheConfirmation()
	{
		var host = Render<RadzenDialog>();
		Render<AccountSheet>();
		var cut = await RenderAsync(signedIn: true);

		await cut.Find("#deleteAccount").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll("#accountDeleteConfirm").Should().ContainSingle());
		_ = Session.DidNotReceive().DeleteAccountAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the Appearance row opens the appearance sheet state.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Appearance_Tap_ShouldOpenTheAppearanceSheet()
	{
		var cut = await RenderAsync(signedIn: false);

		await cut.Find("#menuAppearance").ClickAsync();

		Resolve<ParkingTracker.ViewModels.Features.Appearance.AppearanceViewModel>().IsOpen.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the Language row is only for a signed-in user, shows the language in use and opens its sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Language_SignedIn_ShouldShowTheLanguageAndOpenTheSheet()
	{
		var signedOut = await RenderAsync(signedIn: false);
		signedOut.FindAll("#menuLanguage").Should().BeEmpty();
		var cut = await RenderAsync(signedIn: true);

		cut.Find("#menuLanguage .row-sub").TextContent.Should().Be("English");
		await cut.Find("#menuLanguage").ClickAsync();

		Resolve<ParkingTracker.ViewModels.Features.Language.LanguageViewModel>().IsOpen.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the Notifications row opens the notification settings of the phone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Notifications_Tap_ShouldOpenTheNotificationSettingsOfThePhone()
	{
		var cut = await RenderAsync(signedIn: false);

		await cut.Find("#menuNotifications").ClickAsync();

		NotificationSettings.Received(1).Open();
	}

	/// <summary>
	/// Verifies that the Navigation app row shows the chosen application and opens its sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task NavigationApp_Tap_ShouldShowTheChoiceAndOpenTheSheet()
	{
		var cut = await RenderAsync(signedIn: false);

		cut.Find("#menuNavigation .row-sub").TextContent.Should().Be("Waze");
		await cut.Find("#menuNavigation").ClickAsync();

		Resolve<NavigationAppViewModel>().IsOpen.Should().BeTrue();
	}
	#endregion

	#region Pushed View Tests
	/// <summary>
	/// Verifies that the card row pushes the card form under a back header and that the back arrow pops to the list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Card_Tap_ShouldPushTheCardFormAndBackShouldPopToTheList()
	{
		var cut = await RenderAsync(signedIn: false);

		await cut.Find("#menuCard").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.FindAll("#cardForm").Should().ContainSingle());
		cut.Find("#accountCardView .view-title").TextContent.Should().Be("Residents' card");
		cut.FindAll("#accountRows").Should().BeEmpty();
		Resolve<ShellViewModel>().Page.Should().Be(AccountPage.Card);

		await cut.Find("#pushedBack").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.FindAll("#accountRows").Should().ContainSingle());
		cut.FindAll("#cardForm").Should().BeEmpty();
		Resolve<CardViewModel>().IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the vehicle row pushes the vehicle form and that the back button of the phone pops to the list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_Tap_ShouldPushTheVehicleFormAndThePhoneBackButtonShouldPop()
	{
		var cut = await RenderAsync(signedIn: false);

		await cut.Find("#menuVehicle").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.FindAll("#vehicleForm").Should().ContainSingle());
		cut.Find("#accountVehicleView .view-title").TextContent.Should().Be("Vehicle");

		var popped = await cut.InvokeAsync(Resolve<IBackNavigation>().TryGoBack);

		popped.Should().BeTrue();
		await cut.WaitForAssertionAsync(() => cut.FindAll("#accountRows").Should().ContainSingle());
		Resolve<VehicleViewModel>().IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that saving the vehicle pops the pushed view to the list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_Saved_ShouldPopToTheList()
	{
		var cut = await RenderAsync(signedIn: false);
		await cut.Find("#menuVehicle").ClickAsync();
		await cut.WaitForAssertionAsync(() => cut.FindAll("#vehicleForm").Should().ContainSingle());

		await cut.InvokeAsync(() => Resolve<VehicleViewModel>().Close());

		await cut.WaitForAssertionAsync(() => cut.FindAll("#accountRows").Should().ContainSingle());
		Resolve<ShellViewModel>().Page.Should().Be(AccountPage.Main);
	}

	/// <summary>
	/// Verifies that leaving the Account tab closes a form that is still open, so that the next opening reads the saved values.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Dispose_FormStillOpen_ShouldCloseIt()
	{
		var cut = await RenderAsync(signedIn: false);
		await cut.Find("#menuVehicle").ClickAsync();
		await cut.WaitForAssertionAsync(() => cut.FindAll("#vehicleForm").Should().ContainSingle());

		await cut.InvokeAsync(() => Resolve<ShellViewModel>().Select(AppTab.Here));
		cut.Dispose();

		Resolve<VehicleViewModel>().IsOpen.Should().BeFalse();
	}
	#endregion
}
