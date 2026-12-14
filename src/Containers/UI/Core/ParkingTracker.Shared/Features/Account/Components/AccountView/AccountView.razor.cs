using Microsoft.AspNetCore.Components;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Features.Appearance;
using ParkingTracker.ViewModels.Features.Card;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Features.Navigation;
using ParkingTracker.ViewModels.Features.ParkingDetection;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Features.Vehicles;

namespace ParkingTracker.Shared.Features.Account.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The Account tab (ui-design.md section 5.5): the account with the sync line, then the rows Residents' card, Vehicle,
///              Notifications, Navigation app, Appearance, Language (signed in only), Detection diagnostics (a view with the switch of the in-memory
///              recording, ADR-0046) and Privacy and data, then "Sign out" and "Delete account" as destructive
///              rows. The card and the vehicle open as views pushed inside the tab (the <see cref="ShellViewModel"/> holds the stack,
///              so the back button of the phone and the back arrow both pop to the list); a save or a removal pops the view too.
///              Notifications opens the notification settings of the phone, the navigation app, the appearance and the language small sheets, and
///              the privacy notice the page the sign-in screen links to. Sign out and Delete account reuse the flows of the
///              <see cref="AccountViewModel"/>: a sign-out with changes that are not saved and the confirmation of the deletion are
///              asked in the account sheet.
/// </summary>
public sealed partial class AccountView : ViewModelComponent<AccountViewModel>
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the residents' card, whose summary the card row shows and whose form the pushed view holds.
	/// </summary>
	[Inject]
	public CardViewModel Card { get; set; } = null!;

	/// <summary>
	/// Gets or sets the vehicle, whose summary the vehicle row shows and whose form the pushed view holds.
	/// </summary>
	[Inject]
	public VehicleViewModel Vehicle { get; set; } = null!;

	/// <summary>
	/// Gets or sets the colour scheme choice, whose sheet the appearance row opens.
	/// </summary>
	[Inject]
	public AppearanceViewModel Appearance { get; set; } = null!;

	/// <summary>
	/// Gets or sets the language of the app, whose sheet the language row opens.
	/// </summary>
	[Inject]
	public LanguageViewModel LanguageSetting { get; set; } = null!;

	/// <summary>
	/// Gets or sets the navigation application choice, whose sheet the navigation row opens.
	/// </summary>
	[Inject]
	public NavigationAppViewModel Navigation { get; set; } = null!;

	/// <summary>
	/// Gets or sets the detection diagnostics, whose state the row shows and whose view is pushed.
	/// </summary>
	[Inject]
	public DetectionDiagnosticsViewModel Diagnostics { get; set; } = null!;

	/// <summary>
	/// Gets or sets the tab shell, which holds the views pushed over this tab.
	/// </summary>
	[Inject]
	public ShellViewModel Tabs { get; set; } = null!;

	/// <summary>
	/// Gets or sets the notification settings of the phone, which the notifications row opens.
	/// </summary>
	[Inject]
	public INotificationSettings Notifications { get; set; } = null!;

	/// <summary>
	/// Gets or sets the sign-in screen's view model, which opens the privacy notice.
	/// </summary>
	[Inject]
	public SignInViewModel SignIn { get; set; } = null!;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override void OnInitialized()
	{
		base.OnInitialized();
		Card.Changed += OnCardChanged;
		Vehicle.Changed += OnVehicleChanged;
		Appearance.Changed += OnSourceChanged;
		LanguageSetting.Changed += OnSourceChanged;
		Navigation.Changed += OnSourceChanged;
		Diagnostics.Changed += OnSourceChanged;
		Tabs.Changed += OnTabsChanged;
	}

	/// <inheritdoc />
	protected override Task OnInitializedAsync() => ViewModel.RefreshStateAsync();
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Card.Changed -= OnCardChanged;
			Vehicle.Changed -= OnVehicleChanged;
			Appearance.Changed -= OnSourceChanged;
			LanguageSetting.Changed -= OnSourceChanged;
			Navigation.Changed -= OnSourceChanged;
			Diagnostics.Changed -= OnSourceChanged;
			Tabs.Changed -= OnTabsChanged;

			// Leaving the tab drops the pushed views, so a form that is still open must not stay open behind it.
			CloseFormsOutsideTheirViews();
		}

		base.Dispose(disposing);
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles a tap on the card row: loads the saved card into the form, then pushes the view.
	/// </summary>
	/// <returns>A task that completes when the card form was loaded.</returns>
	private async Task OnCardAsync()
	{
		await Card.OpenAsync();
		Tabs.Push(AccountPage.Card);
	}

	/// <summary>
	/// Handles a tap on the vehicle row: loads the saved vehicle into the form, then pushes the view.
	/// </summary>
	private void OnVehicle()
	{
		Vehicle.Open();
		Tabs.Push(AccountPage.Vehicle);
	}

	/// <summary>
	/// Handles a tap on the notifications row.
	/// </summary>
	private void OnNotifications() => Notifications.Open();

	/// <summary>
	/// Handles a tap on the navigation app row.
	/// </summary>
	private void OnNavigation() => Navigation.Open();

	/// <summary>
	/// Handles a tap on the appearance row.
	/// </summary>
	private void OnAppearance() => Appearance.Open();

	/// <summary>
	/// Handles a tap on the language row.
	/// </summary>
	private void OnLanguage() => LanguageSetting.Open();

	/// <summary>
	/// Handles a tap on the detection diagnostics row.
	/// </summary>
	private void OnDiagnostics() => Tabs.Push(AccountPage.Diagnostics);

	/// <summary>
	/// Handles the back arrow of a pushed view.
	/// </summary>
	private void OnBack() => Tabs.GoBack();

	/// <summary>
	/// Handles a tap on "Privacy and data".
	/// </summary>
	/// <returns>A task that completes when the link was handed to the launcher.</returns>
	private Task OnPrivacyAsync() => SignIn.OpenPrivacyNoticeAsync();

	/// <summary>
	/// Handles "Sign out"; changes that are not saved are asked about in the account sheet.
	/// </summary>
	/// <returns>A task that completes when the phone is signed out or the reason it is not was recorded.</returns>
	private Task OnSignOutAsync() => ViewModel.SignOutAsync();

	/// <summary>
	/// Handles "Delete account": the account sheet opens with the confirmation.
	/// </summary>
	/// <returns>A task that completes when the sheet is open.</returns>
	private Task OnDeleteAsync() => ViewModel.OpenToDeleteAsync();

	/// <summary>
	/// Renders the view again when the appearance, the language or the navigation app changed, which its rows show. The events can come from any thread.
	/// </summary>
	/// <param name="sender">The view model that changed.</param>
	/// <param name="e">Not used.</param>
	private void OnSourceChanged(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);

	/// <summary>
	/// Pops the card view when the form closed, which a save does, and renders the card row again.
	/// </summary>
	/// <param name="sender">The card view model.</param>
	/// <param name="e">Not used.</param>
	private void OnCardChanged(object? sender, EventArgs e)
	{
		_ = InvokeAsync(() =>
		{
			if (Tabs.Page == AccountPage.Card && !Card.IsOpen)
			{
				Tabs.GoBack();
			}

			StateHasChanged();
		});
	}

	/// <summary>
	/// Pops the vehicle view when the form closed, which a save or a removal does, and renders the vehicle row again.
	/// </summary>
	/// <param name="sender">The vehicle view model.</param>
	/// <param name="e">Not used.</param>
	private void OnVehicleChanged(object? sender, EventArgs e)
	{
		_ = InvokeAsync(() =>
		{
			if (Tabs.Page == AccountPage.Vehicle && !Vehicle.IsOpen)
			{
				Tabs.GoBack();
			}

			StateHasChanged();
		});
	}

	/// <summary>
	/// Closes a form whose view was popped, for example by the back button, and renders the view again.
	/// </summary>
	/// <param name="sender">The tab shell.</param>
	/// <param name="e">Not used.</param>
	private void OnTabsChanged(object? sender, EventArgs e)
	{
		_ = InvokeAsync(() =>
		{
			CloseFormsOutsideTheirViews();
			StateHasChanged();
		});
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Closes the card and the vehicle form when their view is not the one shown, so that opening them again reads the saved values.
	/// </summary>
	private void CloseFormsOutsideTheirViews()
	{
		if (Card.IsOpen && Tabs.Page != AccountPage.Card)
		{
			Card.Close();
		}

		if (Vehicle.IsOpen && Tabs.Page != AccountPage.Vehicle)
		{
			Vehicle.Close();
		}
	}
	#endregion
}
