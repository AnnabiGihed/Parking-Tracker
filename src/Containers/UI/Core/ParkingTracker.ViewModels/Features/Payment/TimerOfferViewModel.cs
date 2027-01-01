using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.SpotCheck;

namespace ParkingTracker.ViewModels.Features.Payment;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 01-2027
/// Purpose     : Offers the parking timer once when the user comes back after opening a payment application. It never starts the timer:
///              accepting opens the timer sheet, where the user picks the length and starts it. The expected return is held in memory
///              only, so it is lost when the phone closes the app in the meantime.
/// </summary>
public sealed class TimerOfferViewModel : ViewModelBase, IDialogViewModel
{
	#region Fields
	/// <summary>
	/// The parked car, which holds the timer and its sheet.
	/// </summary>
	private readonly CarViewModel car;

	/// <summary>
	/// The sheet with the payment buttons, which makes room for the offer.
	/// </summary>
	private readonly SpotDetailsViewModel details;

	/// <summary>
	/// Whether a payment application was opened and the user has not come back yet.
	/// </summary>
	private bool isReturnExpected;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="TimerOfferViewModel"/> class.
	/// </summary>
	/// <param name="car">The parked car, which holds the timer and its sheet.</param>
	/// <param name="details">The sheet with the payment buttons.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public TimerOfferViewModel(CarViewModel car, SpotDetailsViewModel details)
	{
		ArgumentNullException.ThrowIfNull(car);
		ArgumentNullException.ThrowIfNull(details);
		this.car = car;
		this.details = details;
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public bool IsOpen { get; private set; }
	#endregion

	#region Public Methods
	/// <summary>
	/// Remembers that a payment application was opened, so that the next return to the app offers the timer.
	/// </summary>
	public void ExpectReturn()
	{
		isReturnExpected = true;
	}

	/// <summary>
	/// Handles a return to the app: offers the timer when a payment application was opened before, no timer runs and the
	/// timer sheet is not open already.
	/// </summary>
	public void HandleReturn()
	{
		if (!isReturnExpected)
		{
			return;
		}

		isReturnExpected = false;
		if (car.IsTimerRunning || car.IsOpen)
		{
			return;
		}

		CloseDetails();
		IsOpen = true;
		NotifyChanged();
	}

	/// <summary>
	/// Withdraws the offer, open or still expected, and closes the spot details. Call it before the timer sheet opens for another reason.
	/// </summary>
	public void Withdraw()
	{
		isReturnExpected = false;
		CloseDetails();
		if (IsOpen)
		{
			Close();
		}
	}

	/// <summary>
	/// Accepts the offer: closes it and opens the timer sheet. The timer starts only when the user starts it there.
	/// </summary>
	public void Accept()
	{
		Close();
		car.OpenTimerSheet();
	}

	/// <inheritdoc />
	/// <remarks>Closing refuses the offer; it comes back only after another payment application was opened.</remarks>
	public void Close()
	{
		IsOpen = false;
		NotifyChanged();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Closes the spot details to make room for another dialog. Only one can be open: closing one of two stacked dialogs tells both view
	/// models that they were closed.
	/// </summary>
	private void CloseDetails()
	{
		if (details.IsOpen)
		{
			details.Close();
		}
	}
	#endregion
}
