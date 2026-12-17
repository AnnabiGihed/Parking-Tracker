namespace ParkingTracker.ViewModels.Features.Shared.Settings;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Tells the stores of the account resources that the account the phone shows is gone or replaced: after a sign-out or the
///              deletion of the account (ADR-0043). A store that remembers what it read (the card, the places, the vehicle, the preferences, the
///              parked car) must forget it, or the next account on the same phone would see the data of the previous one. One instance is
///              shared by the stores.
/// </summary>
public sealed class AccountDataResetNotice
{
	#region Events
	/// <summary>
	/// Occurs when the data of the account the phone showed must be forgotten.
	/// </summary>
	public event EventHandler? DataReset;
	#endregion

	#region Public Methods
	/// <summary>
	/// Raises <see cref="DataReset"/>.
	/// </summary>
	public void Raise()
	{
		DataReset?.Invoke(this, EventArgs.Empty);
	}
	#endregion
}
