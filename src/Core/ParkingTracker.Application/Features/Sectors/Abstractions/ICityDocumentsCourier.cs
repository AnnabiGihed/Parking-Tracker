namespace ParkingTracker.Application.Features.Sectors.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Carries the official documents of the City of Brussels from the City's website to our server, when the server asks this
///              phone for them because it cannot read the website itself (ADR-0053). The server only asks the phone of an account on
///              the admin allow-list. Nothing is shown to the user and nothing is stored on the phone.
/// </summary>
public interface ICityDocumentsCourier
{
	#region Methods
	/// <summary>
	/// Delivers the documents one after the other and stops at the first failure; after a failure it does nothing for 24 hours. A call
	/// while a delivery runs does nothing.
	/// </summary>
	/// <param name="addresses">The addresses the server asks for; empty for none.</param>
	/// <param name="cancellationToken">Cancels the delivery.</param>
	/// <returns>A task that completes when the delivery ended; a failure is logged, never thrown.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	Task DeliverAsync(IReadOnlyList<string> addresses, CancellationToken cancellationToken = default);
	#endregion
}
