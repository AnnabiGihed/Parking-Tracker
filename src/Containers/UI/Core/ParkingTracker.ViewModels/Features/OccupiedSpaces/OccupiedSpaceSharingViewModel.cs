using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The switch in the Account tab that shows the exact space of the parked car to every signed-in user (ADR-0054), and the sheet that
///              says what others can see. The sheet opens every time the switch is turned on, and only its confirmation gives the consent.
///              The switch needs the parking alerts, because without them the app does not notice that the car left.
/// </summary>
public sealed class OccupiedSpaceSharingViewModel : ViewModelBase, IDialogViewModel, IDisposable
{
	#region Fields
	/// <summary>
	/// The consent of the account.
	/// </summary>
	private readonly IOccupiedSpaceConsent consent;

	/// <summary>
	/// The client configuration, which says whether the server offers the feature.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// Says whether the background service that notices a departure runs.
	/// </summary>
	private readonly IParkingAlertCoordinator alerts;

	/// <summary>
	/// The physical activity permission, without which a departure is noticed late or not at all.
	/// </summary>
	private readonly IActivityRecognitionPermissions activity;

	/// <summary>
	/// The shared car (ADR-0058).
	/// </summary>
	private readonly ICarShareStore shares;

	/// <summary>
	/// Whether a read of the consent ended, so that a first read that still runs is not reported as unknown.
	/// </summary>
	private bool wasRead;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpaceSharingViewModel"/> class.
	/// </summary>
	/// <param name="consent">The consent of the account.</param>
	/// <param name="config">The client configuration, which says whether the server offers the feature.</param>
	/// <param name="alerts">Says whether the background service that notices a departure runs.</param>
	/// <param name="activity">The physical activity permission.</param>
	/// <param name="shares">The shared car.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public OccupiedSpaceSharingViewModel(IOccupiedSpaceConsent consent, IClientConfigProvider config, IParkingAlertCoordinator alerts, IActivityRecognitionPermissions activity, ICarShareStore shares)
	{
		ArgumentNullException.ThrowIfNull(consent);
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(alerts);
		ArgumentNullException.ThrowIfNull(activity);
		ArgumentNullException.ThrowIfNull(shares);
		this.consent = consent;
		this.config = config;
		this.alerts = alerts;
		this.activity = activity;
		this.shares = shares;
		shares.Changed += OnOutsideChanged;
		consent.Changed += OnOutsideChanged;
		config.Changed += OnOutsideChanged;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the server holds the consent, as far as the phone knows.
	/// </summary>
	public bool IsOn => consent.IsOn == true;

	/// <summary>
	/// Gets a value indicating whether the switch can be used: the consent is known and no choice is being saved.
	/// </summary>
	public bool CanSwitch => !IsBusy && consent.IsOn is not null;

	/// <summary>
	/// Gets a value indicating whether the driver is told that the consent could not be read, so that "off" is never shown for "unknown".
	/// </summary>
	public bool IsUnknown => wasRead && !IsBusy && consent.IsOn is null;

	/// <summary>
	/// Gets a value indicating whether the switch is drawn: while the server offers the feature, and also when it is on, so that it can
	/// always be switched off.
	/// </summary>
	public bool IsVisible => IsOn || config.Current.OccupiedSpaces;

	/// <summary>
	/// Gets a value indicating whether the car is shared, so that nobody sees its exact space meanwhile.
	/// </summary>
	public bool IsPaused => shares.IsShared;

	/// <inheritdoc />
	public bool IsOpen { get; private set; }

	/// <summary>
	/// Gets a value indicating whether a choice is being saved.
	/// </summary>
	public bool IsBusy { get; private set; }

	/// <summary>
	/// Gets why the last choice was not saved, or an empty text.
	/// </summary>
	public string ErrorText { get; private set; } = string.Empty;

	/// <summary>
	/// Gets a number that grows when the switch must be drawn again at the saved value, because the control keeps the position the
	/// finger gave it.
	/// </summary>
	public int SwitchGeneration { get; private set; }
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the consent. After a failed read a known value stays, and an unknown one is told.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when the value is read.</returns>
	public async Task LoadAsync(CancellationToken cancellationToken = default)
	{
		if ((await consent.RefreshAsync(cancellationToken).ConfigureAwait(false)).IsSuccess)
		{
			ErrorText = string.Empty;
		}

		wasRead = true;
		NotifyChanged();
	}

	/// <summary>
	/// Follows the switch: off withdraws the consent at once, on opens the sheet when the parking alerts can notice a departure.
	/// </summary>
	/// <param name="wantsOn">The position the driver gave the switch.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task that completes when the choice is saved, or the sheet or a message is shown.</returns>
	public async Task SwitchAsync(bool wantsOn, CancellationToken cancellationToken = default)
	{
		if (IsBusy)
		{
			return;
		}

		ErrorText = string.Empty;
		if (!wantsOn)
		{
			await SaveAsync(consent.WithdrawAsync, cancellationToken).ConfigureAwait(false);
			return;
		}

		if (await NoticesDeparturesAsync(cancellationToken).ConfigureAwait(false))
		{
			IsOpen = true;
		}
		else
		{
			ErrorText = OccupiedSpaceTexts.NeedsAlerts;
		}

		ShowSavedValue();
	}

	/// <summary>
	/// Gives the consent after the driver read the sheet, and closes it when the server stored it.
	/// </summary>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task that completes when the consent is saved or the sheet shows why not.</returns>
	public async Task ConfirmAsync(CancellationToken cancellationToken = default)
	{
		if (IsBusy || !IsOpen)
		{
			return;
		}

		ErrorText = string.Empty;
		if (await SaveAsync(consent.GiveAsync, cancellationToken).ConfigureAwait(false))
		{
			IsOpen = false;
			NotifyChanged();
		}
	}

	/// <inheritdoc />
	public void Close()
	{
		if (!IsOpen)
		{
			return;
		}

		IsOpen = false;
		ErrorText = string.Empty;
		ShowSavedValue();
	}
	#endregion

	#region IDisposable Implementation
	/// <summary>
	/// Stops listening to the consent and the client configuration.
	/// </summary>
	public void Dispose()
	{
		consent.Changed -= OnOutsideChanged;
		config.Changed -= OnOutsideChanged;
		shares.Changed -= OnOutsideChanged;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether the app can notice that the car leaves: the alerts run in the background and may read the physical activity.
	/// </summary>
	/// <param name="cancellationToken">Cancels the check.</param>
	/// <returns>A task with <see langword="true"/> when a departure would be noticed.</returns>
	private async Task<bool> NoticesDeparturesAsync(CancellationToken cancellationToken)
	{
		return await alerts.ShouldRunAsync(cancellationToken).ConfigureAwait(false) && await activity.IsGrantedAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Runs a save while the switch is disabled, and keeps a message when it failed.
	/// </summary>
	/// <param name="save">The save.</param>
	/// <param name="cancellationToken">Cancels the save.</param>
	/// <returns>A task with <see langword="true"/> when the server stored the choice.</returns>
	private async Task<bool> SaveAsync(Func<CancellationToken, Task<Result>> save, CancellationToken cancellationToken)
	{
		IsBusy = true;
		NotifyChanged();
		try
		{
			var saved = await save(cancellationToken).ConfigureAwait(false);
			ErrorText = saved.IsSuccess ? string.Empty : OccupiedSpaceTexts.SaveFailed;
			return saved.IsSuccess;
		}
		finally
		{
			IsBusy = false;
			ShowSavedValue();
		}
	}

	/// <summary>
	/// Draws the switch again at the value the server holds.
	/// </summary>
	private void ShowSavedValue()
	{
		SwitchGeneration++;
		NotifyChanged();
	}

	/// <summary>
	/// Draws the switch again when the consent or the client configuration changed elsewhere, for example in the Car tab.
	/// </summary>
	/// <param name="sender">The source of the change.</param>
	/// <param name="e">No data.</param>
	private void OnOutsideChanged(object? sender, EventArgs e) => ShowSavedValue();
	#endregion
}
