using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Payment;

namespace ParkingTracker.Shared.Features.Payment.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 01-2027
/// Purpose     : The small window that offers the parking timer when the user comes back from a payment application. It is shown as a
///              bottom sheet through the <c>DialogBridge</c>; closing it in any way refuses the offer.
/// </summary>
public sealed partial class TimerOffer : ViewModelComponent<TimerOfferViewModel>
{
	#region Event Handlers
	/// <summary>
	/// Handles "Set the timer": the timer sheet opens.
	/// </summary>
	private void OnAccept() => ViewModel.Accept();

	/// <summary>
	/// Handles "Not now": the window closes and no timer starts.
	/// </summary>
	private void OnRefuse() => ViewModel.Close();
	#endregion
}
