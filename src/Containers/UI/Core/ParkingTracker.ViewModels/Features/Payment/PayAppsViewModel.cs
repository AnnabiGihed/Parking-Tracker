using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.Payment;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 01-2027
/// Purpose     : The payment buttons of a paid spot: opens the payment application, or else its store page or website, and copies the
///              saved number plate so that the user can paste it there. Nothing is handed to the payment application.
/// </summary>
public sealed class PayAppsViewModel : ViewModelBase
{
	#region Fields
	/// <summary>
	/// Opens the payment application, its store page or its website.
	/// </summary>
	private readonly ILinkLauncher launcher;

	/// <summary>
	/// Receives the plate the user copies.
	/// </summary>
	private readonly ISensitiveClipboard clipboard;

	/// <summary>
	/// Port to the saved vehicle, whose plate comes first.
	/// </summary>
	private readonly IVehicleStore vehicles;

	/// <summary>
	/// Port to the saved card, whose plate is used when the vehicle has none.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// Shows the short messages.
	/// </summary>
	private readonly ToastViewModel toast;

	/// <summary>
	/// Offers the parking timer when the user comes back from the payment application.
	/// </summary>
	private readonly TimerOfferViewModel timerOffer;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PayAppsViewModel"/> class; the plate is read by <see cref="LoadPlateAsync"/>.
	/// </summary>
	/// <param name="launcher">Opens the payment application, its store page or its website.</param>
	/// <param name="clipboard">Receives the plate the user copies.</param>
	/// <param name="vehicles">Port to the saved vehicle.</param>
	/// <param name="settings">Port to the saved card.</param>
	/// <param name="toast">Shows the short messages.</param>
	/// <param name="timerOffer">Offers the parking timer on the return.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public PayAppsViewModel(ILinkLauncher launcher, ISensitiveClipboard clipboard, IVehicleStore vehicles, ISettingsStore settings, ToastViewModel toast, TimerOfferViewModel timerOffer)
	{
		ArgumentNullException.ThrowIfNull(launcher);
		ArgumentNullException.ThrowIfNull(clipboard);
		ArgumentNullException.ThrowIfNull(vehicles);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(toast);
		ArgumentNullException.ThrowIfNull(timerOffer);
		this.launcher = launcher;
		this.clipboard = clipboard;
		this.vehicles = vehicles;
		this.settings = settings;
		this.toast = toast;
		this.timerOffer = timerOffer;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the saved plate the user can copy; empty when none is saved or it could not be read.
	/// </summary>
	public string Plate { get; private set; } = string.Empty;

	/// <summary>
	/// Gets a value indicating whether there is a plate to copy.
	/// </summary>
	public bool HasPlate => Plate.Length > 0;
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the plate to offer: the one of the saved vehicle, or the one of the card when the vehicle has none. Call it each time
	/// the buttons appear, because the plate or the account may have changed.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when the plate was read.</returns>
	public async Task LoadPlateAsync(CancellationToken cancellationToken = default)
	{
		Plate = string.Empty;
		Plate = await ReadPlateAsync(cancellationToken).ConfigureAwait(false) ?? string.Empty;
		NotifyChanged();
	}

	/// <summary>
	/// Opens a payment application: the application itself, else its store page, else its website. When one of them opened, the timer
	/// is offered on the return; when none did, the user is told.
	/// </summary>
	/// <param name="app">The application to open.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when something opened or the user was told that nothing could.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	public async Task OpenAsync(PayApp app, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(app);
		var isOpened = await launcher.OpenAppAsync(app.PackageName, cancellationToken).ConfigureAwait(false)
			|| await launcher.OpenAsync(app.StorePage, cancellationToken).ConfigureAwait(false)
			|| await launcher.OpenAsync(app.Website, cancellationToken).ConfigureAwait(false);
		if (isOpened)
		{
			timerOffer.ExpectReturn();
			return;
		}

		toast.Show(ResourceText.Format(SpotCheckTexts.PayAppNotOpened, app.Name));
	}

	/// <summary>
	/// Copies the plate; nothing happens without one. The app confirms the copy only when the phone does not.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the plate is on the clipboard.</returns>
	public async Task CopyPlateAsync(CancellationToken cancellationToken = default)
	{
		if (!HasPlate)
		{
			return;
		}

		if (!await clipboard.CopyAsync(Plate, cancellationToken).ConfigureAwait(false))
		{
			toast.Show(SpotCheckTexts.PlateCopied);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the plate of the vehicle, or the one of the card when the vehicle has none.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the plate, or <see langword="null"/> when there is none to offer.</returns>
	private async Task<string?> ReadPlateAsync(CancellationToken cancellationToken)
	{
		try
		{
			var vehicle = await vehicles.GetAsync(cancellationToken).ConfigureAwait(false);
			return string.IsNullOrEmpty(vehicle?.Plate)
				? (await settings.GetCardOrNoneAsync().ConfigureAwait(false))?.Plate
				: vehicle.Plate;
		}
		catch (SavedDataUnreadableException)
		{
			// The vehicle may have another plate than the card, so an unreadable vehicle offers none: a wrong plate means a fine.
			return null;
		}
	}
	#endregion
}
