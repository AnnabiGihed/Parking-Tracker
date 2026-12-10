using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Shared.Features.Appearance.Services;
using ParkingTracker.ViewModels.Features.Appearance;
using ParkingTracker.ViewModels.Features.FirstRun;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Features.Navigation;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Features.Shared.Settings.Legacy;
using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.Shared.Features.Shared.Layout;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The shell of the app: the page, which fills the screen, and the toast that every feature can use. Nothing is shown
///              until the start-up gate finished (ADR-0008, ADR-0026): the copy of the saved data of the previous version, the
///              schema of the device database and the move of the card, car and timer into it, so that no screen reads the card
///              or the car before they were copied. The wait is bounded: every step ends, successfully or not, within its own time
///              limit (<see cref="LegacyDataMigration.RunTimeout"/>) and the gate never throws, so the shell always opens.
///              Then (stage S9) it decides what to show: the update screen when this app is older than the minimum version of the
///              server (also for the minimum kept from the last answer, so that an offline start is blocked too), the page while the
///              phone holds a session, and the sign-in screen otherwise (mandatory sign-in, ADR-0015). The session is read from the
///              keystore only: no call to the server and no refresh, so that an offline start with an expired access token still
///              shows the map. It listens to the session-changed event of the token store (a sign-in, a sign-out, an account deleted or
///              a refresh token the server rejected) and to the configuration, and draws again on the UI thread. Swapping the page out
///              disposes its components, which cancels their work in flight. After a sign-in and before the tabs it shows the first-run flow
///              until the user went through it once (ui-design.md section 5.1). After a sign-in and at start-up it refreshes the
///              configuration in the background. It puts the language of the app on the page (<c>lang</c>) and loads the page again when a
///              language is applied, so that every screen reads its texts in it (ADR-0044). It puts the chosen colour scheme on the page and on the status bar of the phone, and returns the
///              tab shell to the Here tab when the session changes.
/// </summary>
public sealed partial class MainLayout : LayoutComponentBase, IDisposable
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the start-up gate: the migration of the saved data of the previous version and the device database.
	/// </summary>
	[Inject]
	public StartupGate Gate { get; set; } = null!;

	/// <summary>
	/// Gets or sets the account on the API, which says whether the phone holds a session.
	/// </summary>
	[Inject]
	public ISessionClient Session { get; set; } = null!;

	/// <summary>
	/// Gets or sets the store of the session tokens, whose change event tells when the user signed in or out.
	/// </summary>
	[Inject]
	public ISessionTokenStore Tokens { get; set; } = null!;

	/// <summary>
	/// Gets or sets the configuration the server gives the phone, which holds the minimum app version.
	/// </summary>
	[Inject]
	public IClientConfigProvider Config { get; set; } = null!;

	/// <summary>
	/// Gets or sets the colour scheme choice of the user.
	/// </summary>
	[Inject]
	public AppearanceViewModel Appearance { get; set; } = null!;

	/// <summary>
	/// Gets or sets the language of the app, which the page is loaded again for when it changes.
	/// </summary>
	[Inject]
	public LanguageViewModel Language { get; set; } = null!;

	/// <summary>
	/// Gets or sets the navigation of the page, which reloads it after a change of language.
	/// </summary>
	[Inject]
	public NavigationManager Pages { get; set; } = null!;

	/// <summary>
	/// Gets or sets the script that puts the colour scheme on the page.
	/// </summary>
	[Inject]
	public AppearanceScript Theme { get; set; } = null!;

	/// <summary>
	/// Gets or sets the navigation application choice of the user, which "Go there" uses from the first screen on.
	/// </summary>
	[Inject]
	public NavigationAppViewModel Navigation { get; set; } = null!;

	/// <summary>
	/// Gets or sets the port that gives the status bar of the phone the colours of the scheme.
	/// </summary>
	[Inject]
	public IStatusBarStyle StatusBar { get; set; } = null!;

	/// <summary>
	/// Gets or sets the tab shell, which starts on the Here tab after every sign-in and sign-out.
	/// </summary>
	[Inject]
	public ShellViewModel Tabs { get; set; } = null!;

	/// <summary>
	/// Gets or sets the first-run flow, which is shown after the sign-in until it was completed once.
	/// </summary>
	[Inject]
	public FirstRunViewModel FirstRun { get; set; } = null!;
	#endregion

	#region Fields
	/// <summary>
	/// Cancels the work of the shell when it is disposed.
	/// </summary>
	private readonly CancellationTokenSource lifetime = new();

	/// <summary>
	/// Whether the migration finished, so that the page may read the settings.
	/// </summary>
	private bool ready;

	/// <summary>
	/// Whether the phone holds a session.
	/// </summary>
	private bool isSignedIn;

	/// <summary>
	/// Whether this app is older than the minimum version.
	/// </summary>
	private bool isUpdateRequired;

	/// <summary>
	/// Whether the first-run flow is shown instead of the page.
	/// </summary>
	private bool isFirstRun;

	/// <summary>
	/// Whether the events are subscribed, so that they are unsubscribed once.
	/// </summary>
	private bool subscribed;

	/// <summary>
	/// Whether the component was disposed, so that a late event draws nothing.
	/// </summary>
	private bool disposed;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override async Task OnInitializedAsync()
	{
		await Gate.RunOnceAsync();
		await Config.InitializeAsync(lifetime.Token);
		Tokens.SessionChanged += OnSessionChanged;
		Config.Changed += OnConfigChanged;
		Appearance.Changed += OnAppearanceChanged;
		FirstRun.Changed += OnFirstRunChanged;
		Language.LanguageApplied += OnLanguageApplied;
		subscribed = true;
		isSignedIn = await ReadSessionAsync();
		isUpdateRequired = Config.IsUpdateRequired;
		await Appearance.LoadAsync();
		await Language.LoadAsync();
		await ApplyLanguageToPageAsync();
		await Navigation.LoadAsync();
		if (isSignedIn)
		{
			await StartFirstRunAsync();
		}

		ready = true;
		if (isSignedIn)
		{
			StartConfigRefresh();
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		disposed = true;
		if (subscribed)
		{
			Tokens.SessionChanged -= OnSessionChanged;
			Config.Changed -= OnConfigChanged;
			Appearance.Changed -= OnAppearanceChanged;
			FirstRun.Changed -= OnFirstRunChanged;
			Language.LanguageApplied -= OnLanguageApplied;
		}

		lifetime.Cancel();
		lifetime.Dispose();
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Puts the chosen colour scheme on the page when the choice is read or changed. The event can come from any thread, so the work moves to the UI thread.
	/// </summary>
	/// <param name="sender">The appearance view model.</param>
	/// <param name="e">Nothing.</param>
	private void OnAppearanceChanged(object? sender, EventArgs e)
	{
		if (!disposed)
		{
			_ = InvokeAsync(ApplyAppearanceAsync);
		}
	}

	/// <summary>
	/// Loads the page again after the language was applied, because the texts of every screen are read once when the screen is drawn. The
	/// event can come from any thread, so the work moves to the UI thread. The start of the next load sets the language of the page.
	/// </summary>
	/// <param name="sender">The language view model.</param>
	/// <param name="e">Nothing.</param>
	private void OnLanguageApplied(object? sender, EventArgs e)
	{
		if (!disposed)
		{
			_ = InvokeAsync(() => Pages.NavigateTo(Pages.Uri, forceLoad: true));
		}
	}

	/// <summary>
	/// Swaps the first-run flow and the page when the flow starts or ends. The event can come from any thread, so the work moves to the UI thread.
	/// </summary>
	/// <param name="sender">The first-run view model.</param>
	/// <param name="e">Nothing.</param>
	private void OnFirstRunChanged(object? sender, EventArgs e)
	{
		if (!disposed)
		{
			_ = InvokeAsync(ApplyFirstRun);
		}
	}

	/// <summary>
	/// Reads the session again after the tokens were saved or deleted. The event comes from whatever thread saved them, so the work moves
	/// to the UI thread.
	/// </summary>
	/// <param name="sender">The token store.</param>
	/// <param name="e">Nothing.</param>
	private void OnSessionChanged(object? sender, EventArgs e)
	{
		if (!disposed)
		{
			_ = InvokeAsync(ApplySessionAsync);
		}
	}

	/// <summary>
	/// Reads the minimum version again after the configuration changed, on the UI thread.
	/// </summary>
	/// <param name="sender">The configuration.</param>
	/// <param name="e">Nothing.</param>
	private void OnConfigChanged(object? sender, EventArgs e)
	{
		if (!disposed)
		{
			_ = InvokeAsync(ApplyConfig);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sets the theme of the page and the colours of the status bar. A page that cannot be reached leaves the phone's scheme in place.
	/// </summary>
	/// <returns>A task that completes when the theme was applied.</returns>
	private async Task ApplyAppearanceAsync()
	{
		StatusBar.Apply(Appearance.Mode);
		try
		{
			await Theme.ApplyAsync(Appearance.ThemeName);
		}
		catch (JSException)
		{
			// The colour scheme is cosmetic: the page keeps the scheme of the phone.
		}
		catch (InvalidOperationException)
		{
			// The page is not connected yet or any more.
		}
	}

	/// <summary>
	/// Sets the <c>lang</c> attribute of the page. A page that cannot be reached keeps the static <c>en</c> of the start page.
	/// </summary>
	/// <returns>A task that completes when the attribute was set.</returns>
	private async Task ApplyLanguageToPageAsync()
	{
		try
		{
			await Theme.SetLanguageAsync(Language.Current.Code);
		}
		catch (JSException)
		{
			// The attribute only helps assistive technology; the screens already show the language.
		}
		catch (InvalidOperationException)
		{
			// The page is not connected yet or any more.
		}
	}

	/// <summary>
	/// Shows the sign-in screen or the page to match the session, and draws only when that changed: a refresh that saves new tokens for the
	/// same session must not draw the page again.
	/// </summary>
	/// <returns>A task that completes when the state was applied.</returns>
	private async Task ApplySessionAsync()
	{
		var signedIn = await ReadSessionAsync();
		if (disposed || signedIn == isSignedIn)
		{
			return;
		}

		isSignedIn = signedIn;
		Tabs.Select(AppTab.Here);
		if (signedIn)
		{
			await StartFirstRunAsync();
		}

		StateHasChanged();
		if (signedIn)
		{
			StartConfigRefresh();
		}
	}

	/// <summary>
	/// Decides whether the first-run flow is shown for the user who is signed in.
	/// </summary>
	/// <returns>A task that completes when the decision was made.</returns>
	private async Task StartFirstRunAsync()
	{
		await FirstRun.StartAsync(lifetime.Token);
		isFirstRun = FirstRun.IsActive;
	}

	/// <summary>
	/// Draws the page again when the first-run flow started or ended.
	/// </summary>
	private void ApplyFirstRun()
	{
		if (disposed || isFirstRun == FirstRun.IsActive)
		{
			return;
		}

		isFirstRun = FirstRun.IsActive;
		StateHasChanged();
	}

	/// <summary>
	/// Shows or hides the update screen to match the configuration.
	/// </summary>
	private void ApplyConfig()
	{
		var required = Config.IsUpdateRequired;
		if (disposed || required == isUpdateRequired)
		{
			return;
		}

		isUpdateRequired = required;
		StateHasChanged();
	}

	/// <summary>
	/// Reads whether the phone holds a session. A keystore that cannot be read counts as signed out, so that the user can sign in again.
	/// </summary>
	/// <returns>A task with <see langword="true"/> when tokens are saved.</returns>
	private async Task<bool> ReadSessionAsync()
	{
		try
		{
			return await Session.IsSignedInAsync(lifetime.Token);
		}
		catch (IOException)
		{
			return false;
		}
		catch (OperationCanceledException)
		{
			return isSignedIn;
		}
	}

	/// <summary>
	/// Starts the refresh of the configuration without waiting for it, so that the page never waits for the network.
	/// </summary>
	private void StartConfigRefresh()
	{
		_ = RefreshConfigAsync();
	}

	/// <summary>
	/// Refreshes the configuration; the provider keeps what it has when the call fails.
	/// </summary>
	/// <returns>A task that completes when the refresh ended or the shell was disposed.</returns>
	private async Task RefreshConfigAsync()
	{
		try
		{
			await Config.RefreshAsync(lifetime.Token);
		}
		catch (OperationCanceledException)
		{
			// The shell was disposed.
		}
		catch (ObjectDisposedException)
		{
			// The shell was disposed while the refresh started.
		}
	}
	#endregion
}
