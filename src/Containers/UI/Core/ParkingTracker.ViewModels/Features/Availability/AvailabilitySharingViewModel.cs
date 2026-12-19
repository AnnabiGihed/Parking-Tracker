using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The switch "Share when I park and leave, anonymously" of the Account tab and its explanation sheet (ADR-0045 section 4).
///              The switch shows what the server holds and changes only after a save succeeded. Turning it on opens the sheet unless the
///              current notice was accepted before, and only its confirmation switches sharing on; closing it leaves sharing off. The switch
///              is hidden while the server says the feature is off, unless it is already on, so that the consent can always be withdrawn.
/// </summary>
public sealed class AvailabilitySharingViewModel : ViewModelBase, IDialogViewModel, IDisposable
{
	#region Fields
	/// <summary>
	/// The consent of the account.
	/// </summary>
	private readonly IAvailabilityConsent consent;

	/// <summary>
	/// The client configuration, which says whether the server runs availability.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// The notice version the account accepted last, or <see langword="null"/> when none.
	/// </summary>
	private string? acceptedVersion;

	/// <summary>
	/// Tells whether a save is running.
	/// </summary>
	private bool isSaving;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilitySharingViewModel"/> class.
	/// </summary>
	/// <param name="consent">The consent of the account.</param>
	/// <param name="config">The client configuration, which says whether the server runs availability.</param>
	public AvailabilitySharingViewModel(IAvailabilityConsent consent, IClientConfigProvider config)
	{
		ArgumentNullException.ThrowIfNull(consent);
		ArgumentNullException.ThrowIfNull(config);
		this.consent = consent;
		this.config = config;
		config.Changed += OnConfigChanged;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the server holds the consent as given.
	/// </summary>
	public bool IsOn { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the switch is shown: the server runs availability, or the consent is already on.
	/// </summary>
	public bool IsVisible => IsOn || config.Current.Availability;

	/// <summary>
	/// Gets a value indicating whether the explanation sheet is open.
	/// </summary>
	public bool IsOpen { get; private set; }

	/// <summary>
	/// Gets a value indicating whether a save is running, which disables the switch.
	/// </summary>
	public bool IsBusy => isSaving;

	/// <summary>
	/// Gets the message of the last failed save, or an empty text.
	/// </summary>
	public string ErrorText { get; private set; } = string.Empty;

	/// <summary>
	/// Gets a number that changes whenever the switch must show the saved value again after it was turned and not saved, so that the
	/// component draws a fresh switch.
	/// </summary>
	public int SwitchGeneration { get; private set; }
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the consent from the server. A failed read leaves what is shown.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when the switch shows the server's value.</returns>
	public async Task LoadAsync(CancellationToken cancellationToken = default)
	{
		var read = await consent.RefreshAsync(cancellationToken).ConfigureAwait(false);
		if (read.IsSuccess)
		{
			IsOn = read.Value.IsOn;
			acceptedVersion = read.Value.NoticeVersion;
		}

		NotifyChanged();
	}

	/// <summary>
	/// Handles the switch being turned. Off is saved at once; on is saved at once only when the current notice was accepted before, and
	/// otherwise the sheet opens and nothing is saved.
	/// </summary>
	/// <param name="wantsOn">Whether the switch was turned on.</param>
	/// <param name="cancellationToken">Cancels the save.</param>
	/// <returns>A task that completes when the switch shows the saved value or the sheet is open.</returns>
	public async Task SwitchAsync(bool wantsOn, CancellationToken cancellationToken = default)
	{
		if (isSaving)
		{
			return;
		}

		ErrorText = string.Empty;
		if (wantsOn && !string.Equals(acceptedVersion, AvailabilityRules.NoticeVersion, StringComparison.Ordinal))
		{
			IsOpen = true;
			ShowSavedValue();
			return;
		}

		await SaveAsync(wantsOn, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Handles the confirmation in the sheet: saves the consent as given and closes the sheet once it is saved. A second confirmation while the
	/// save runs is ignored, and a failed save keeps the sheet open with the message, so that the driver can try again.
	/// </summary>
	/// <param name="cancellationToken">Cancels the save.</param>
	/// <returns>A task that completes when the switch shows the saved value.</returns>
	public async Task ConfirmAsync(CancellationToken cancellationToken = default)
	{
		if (isSaving)
		{
			return;
		}

		ErrorText = string.Empty;
		if (await SaveAsync(isOn: true, cancellationToken).ConfigureAwait(false))
		{
			IsOpen = false;
			NotifyChanged();
		}
	}

	/// <summary>
	/// Closes the sheet without saving, which leaves sharing off.
	/// </summary>
	public void Close()
	{
		if (!IsOpen)
		{
			return;
		}

		IsOpen = false;
		ShowSavedValue();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		config.Changed -= OnConfigChanged;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Saves the consent; on a failure the switch keeps the value the server holds and the message says so.
	/// </summary>
	/// <param name="isOn">The consent to save.</param>
	/// <param name="cancellationToken">Cancels the save.</param>
	/// <returns>A task with <see langword="true"/> when the consent was saved, once the switch shows the saved value.</returns>
	private async Task<bool> SaveAsync(bool isOn, CancellationToken cancellationToken)
	{
		isSaving = true;
		NotifyChanged();
		try
		{
			var saved = await consent.SetAsync(isOn, cancellationToken).ConfigureAwait(false);
			if (saved.IsSuccess)
			{
				IsOn = isOn;
				acceptedVersion = isOn ? AvailabilityRules.NoticeVersion : acceptedVersion;
				return true;
			}

			ErrorText = AvailabilityTexts.SaveFailed;
			return false;
		}
		finally
		{
			isSaving = false;
			ShowSavedValue();
		}
	}

	/// <summary>
	/// Makes the switch show the saved value again, whatever the user turned it to.
	/// </summary>
	private void ShowSavedValue()
	{
		SwitchGeneration++;
		NotifyChanged();
	}

	/// <summary>
	/// Draws the switch again when the server's configuration changed, which can show or hide it.
	/// </summary>
	/// <param name="sender">The configuration provider.</param>
	/// <param name="e">Not used.</param>
	private void OnConfigChanged(object? sender, EventArgs e) => NotifyChanged();
	#endregion
}
