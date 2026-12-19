using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Shares that a car parked or left a street, only when every condition of ADR-0045 section 2 holds. Each call returns a task
///              that ends when the event was sent or dropped; callers do not wait for it. By contract no member ever throws, and the task it returns
///              never faults, so a caller needs no try/catch and sharing cannot delay or break the detection, the notification or the clearing
///              of the car.
/// </summary>
public interface IAvailabilitySender
{
	#region Methods
	/// <summary>
	/// Reports a confirmed stop of the detection.
	/// </summary>
	/// <param name="place">Where the car stopped.</param>
	/// <param name="accuracyMetres">The accuracy of the fix, or <see langword="null"/> when the device gave none.</param>
	/// <returns>A task that ends when the event was sent or dropped.</returns>
	Task ReportStopConfirmedAsync(GeoPoint place, double? accuracyMetres);

	/// <summary>
	/// Reports a car the driver saved by hand at the car.
	/// </summary>
	/// <param name="place">Where the car was saved.</param>
	/// <param name="accuracyMetres">The accuracy of the fix.</param>
	/// <param name="fixReceivedAt">When the phone received the fix; only a fresh one counts.</param>
	/// <returns>A task that ends when the event was sent or dropped.</returns>
	Task ReportSavedByHandAsync(GeoPoint place, double accuracyMetres, DateTimeOffset fixReceivedAt);

	/// <summary>
	/// Reports a detected drive away from the saved car.
	/// </summary>
	/// <param name="parkedPlace">Where the car stood; the segment is the one of this place, not of where the phone is now.</param>
	/// <param name="accuracyMetres">
	/// The accuracy of the fix the car was saved at, or <see langword="null"/> when it is unknown; an unknown or poor one sends nothing.
	/// </param>
	/// <returns>A task that ends when the event was sent or dropped.</returns>
	Task ReportLeftAsync(GeoPoint parkedPlace, double? accuracyMetres);

	/// <summary>
	/// Drops every event that waits, as when the consent is withdrawn or the account changes.
	/// </summary>
	void DropAll();
	#endregion
}
