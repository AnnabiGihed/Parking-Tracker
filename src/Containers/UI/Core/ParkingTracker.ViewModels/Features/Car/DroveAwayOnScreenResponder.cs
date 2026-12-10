using ParkingTracker.Application.Resources;
using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.ViewModels.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the screen does when the background watcher finds that the user drove away from the saved car while the app is
///              on screen: it shows the message "You drove away" instead of a notification and reads the saved car again, which the
///              handler cleared, so that the car chip disappears. The host relay only passes the event here, so the behaviour is
///              testable without a phone.
/// </summary>
public sealed class DroveAwayOnScreenResponder
{
	#region Fields
	/// <summary>
	/// The messages of the screen.
	/// </summary>
	private readonly ToastViewModel toast;

	/// <summary>
	/// The car dialog, whose saved car is read again.
	/// </summary>
	private readonly CarViewModel car;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DroveAwayOnScreenResponder"/> class.
	/// </summary>
	/// <param name="toast">The messages of the screen.</param>
	/// <param name="car">The car dialog, whose saved car is read again.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public DroveAwayOnScreenResponder(ToastViewModel toast, CarViewModel car)
	{
		ArgumentNullException.ThrowIfNull(toast);
		ArgumentNullException.ThrowIfNull(car);
		this.toast = toast;
		this.car = car;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Shows the message and reads the saved car again.
	/// </summary>
	/// <returns>A task that completes when the saved car was read.</returns>
	public async Task RespondAsync()
	{
		toast.Show(CarTexts.DroveAwayToast);
		await car.LoadAsync().ConfigureAwait(false);
	}
	#endregion
}
