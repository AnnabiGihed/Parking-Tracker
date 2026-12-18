using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.ViewModels.Features.Card;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Navigation;

namespace ParkingTracker.ViewModels.Features.FirstRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The first-run flow of ui-design.md section 5.1, which the shell shows after the sign-in and before the tabs: Welcome,
///              Location and the residents' card, with a three-dot indicator. It runs only for a user who has neither a card nor seen the
///              earlier welcome dialog, so it keeps the "welcome seen" flag of the settings store: a user who saw that dialog is not shown
///              this flow. "Skip" goes from the first step to the card; the location step is left out when the position is already
///              allowed all the time; "Back" and the back button of the phone return to the step before. The flow ends, and is never
///              shown again, when the card is saved or the user says there is none.
/// </summary>
public sealed class FirstRunViewModel : ViewModelBase, IDisposable
{
	#region Constants
	/// <summary>
	/// The number of steps the indicator shows.
	/// </summary>
	public const int StepCount = 3;
	#endregion

	#region Fields
	/// <summary>
	/// Port to the saved settings, which keep whether the flow ran and the saved card.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// The card form state of the last step.
	/// </summary>
	private readonly CardViewModel card;

	/// <summary>
	/// The stack of things the back button closes.
	/// </summary>
	private readonly IBackNavigation backNavigation;

	/// <summary>
	/// The steps the user came through, the newest last, so that "Back" returns to the step the user saw.
	/// </summary>
	private readonly List<FirstRunStep> history = [];

	/// <summary>
	/// The entry this view model holds on the back stack, or <see langword="null"/> when it holds none.
	/// </summary>
	private IDisposable? backRegistration;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FirstRunViewModel"/> class.
	/// </summary>
	/// <param name="settings">Keeps whether the flow ran and gives the saved card.</param>
	/// <param name="permission">The location permission flow of the location step.</param>
	/// <param name="card">The card form of the last step.</param>
	/// <param name="backNavigation">The stack of things the back button closes.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public FirstRunViewModel(ISettingsStore settings, LocationPermissionViewModel permission, CardViewModel card, IBackNavigation backNavigation)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(permission);
		ArgumentNullException.ThrowIfNull(card);
		ArgumentNullException.ThrowIfNull(backNavigation);
		this.settings = settings;
		Permission = permission;
		this.card = card;
		this.backNavigation = backNavigation;

		// No unsubscription: the permission view model lives as long as this one (same scoped lifetime).
		permission.Changed += OnPermissionChanged;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the flow is shown.
	/// </summary>
	public bool IsActive { get; private set; }

	/// <summary>
	/// Gets the step that is shown.
	/// </summary>
	public FirstRunStep Step { get; private set; } = FirstRunStep.Welcome;

	/// <summary>
	/// Gets the location permission flow the location step shows.
	/// </summary>
	public LocationPermissionViewModel Permission { get; }

	/// <summary>
	/// Gets a value indicating whether there is a step before this one.
	/// </summary>
	public bool CanGoBack => history.Count > 0;
	#endregion

	#region Public Methods
	/// <summary>
	/// Decides whether the flow runs: it does for a user without a card who has not been through it, and then starts on the first step.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the decision is made and the permissions are read.</returns>
	public async Task StartAsync(CancellationToken cancellationToken = default)
	{
		var hasCard = await settings.GetCardOrNoneAsync().ConfigureAwait(false) is not null;
		var done = hasCard || await settings.GetWelcomeSeenAsync().ConfigureAwait(false);
		history.Clear();
		Step = FirstRunStep.Welcome;
		IsActive = !done;
		Apply();
		if (IsActive)
		{
			await Permission.RefreshAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Handles "Next" of the first step: goes to the location step, or to the card when the position is already allowed all the time.
	/// </summary>
	/// <returns>A task that completes when the next step is shown.</returns>
	public Task NextAsync()
	{
		return GoToAsync(Permission.Status.Background == PermissionState.Granted ? FirstRunStep.Card : FirstRunStep.Location);
	}

	/// <summary>
	/// Handles "Skip" of the first step: goes straight to the card.
	/// </summary>
	/// <returns>A task that completes when the card step is shown.</returns>
	public Task SkipAsync() => GoToAsync(FirstRunStep.Card);

	/// <summary>
	/// Handles "Not now" of the location step: goes on to the card without asking.
	/// </summary>
	/// <returns>A task that completes when the card step is shown.</returns>
	public Task NotNowAsync() => GoToAsync(FirstRunStep.Card);

	/// <summary>
	/// Handles "Allow location": asks for the permission through the shared flow, and goes on to the card once the position is
	/// allowed. "All the time" can only be chosen in the settings of the phone, so the permission row on the first screen offers it later.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the request was handled.</returns>
	public async Task AllowLocationAsync(CancellationToken cancellationToken = default)
	{
		await Permission.AllowAlwaysAsync(cancellationToken).ConfigureAwait(false);
		await Permission.RefreshAsync(cancellationToken).ConfigureAwait(false);
		if (Permission.Status.Foreground == PermissionState.Granted)
		{
			await GoToAsync(FirstRunStep.Card).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Handles "Back" and the back button of the phone: returns to the step before. Nothing happens on the first step.
	/// </summary>
	/// <returns>A task that completes when the step is shown.</returns>
	public Task BackAsync()
	{
		if (history.Count == 0)
		{
			return Task.CompletedTask;
		}

		Step = history[^1];
		history.RemoveAt(history.Count - 1);
		Apply();
		return Task.CompletedTask;
	}

	/// <summary>
	/// Ends the flow for good, after the card was saved or when the user has none.
	/// </summary>
	/// <returns>A task that completes when it was remembered.</returns>
	public async Task FinishAsync()
	{
		await settings.SaveWelcomeSeenAsync().ConfigureAwait(false);
		IsActive = false;
		history.Clear();
		Apply();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		backRegistration?.Dispose();
		backRegistration = null;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Shows a step, remembers the one left so that "Back" returns to it, and opens the card form when the card step starts.
	/// </summary>
	/// <param name="step">The step to show.</param>
	/// <returns>A task that completes when the step is shown.</returns>
	private async Task GoToAsync(FirstRunStep step)
	{
		history.Add(Step);
		Step = step;
		if (step == FirstRunStep.Card)
		{
			await card.OpenAsync().ConfigureAwait(false);
		}

		Apply();
	}

	/// <summary>
	/// Brings the entry on the back stack in line with the state and tells the components: the back button has something to close
	/// from the second step on.
	/// </summary>
	private void Apply()
	{
		var needsEntry = IsActive && history.Count > 0;
		if (needsEntry && backRegistration is null)
		{
			backRegistration = backNavigation.Register(OnBack);
		}
		else if (!needsEntry && backRegistration is not null)
		{
			backRegistration.Dispose();
			backRegistration = null;
		}

		NotifyChanged();
	}

	/// <summary>
	/// Handles the back button. The stack removed the entry before calling, so <see cref="BackAsync"/> makes a new one when the state still needs it.
	/// </summary>
	private void OnBack()
	{
		backRegistration = null;
		_ = BackAsync();
	}

	/// <summary>
	/// Passes a change of the permission state on, so that the location step is drawn again.
	/// </summary>
	/// <param name="sender">The permission view model.</param>
	/// <param name="e">Not used.</param>
	private void OnPermissionChanged(object? sender, EventArgs e) => NotifyChanged();
	#endregion
}
