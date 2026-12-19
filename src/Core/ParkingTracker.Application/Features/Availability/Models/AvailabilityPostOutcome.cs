namespace ParkingTracker.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Says what became of one sent event, so that the sender retries only when the request certainly did not reach the server.
/// </summary>
public enum AvailabilityPostOutcome
{
	/// <summary>
	/// The server took the event in (it answers the same whether or not it counts it).
	/// </summary>
	Accepted = 0,

	/// <summary>
	/// The request never left the phone for the server (offline, no connection), so sending it again cannot count it twice.
	/// </summary>
	NotReached = 1,

	/// <summary>
	/// The request may have reached the server, or the server refused it (a timeout, any status other than accepted): it is not sent again.
	/// </summary>
	NotDelivered = 2,
}
