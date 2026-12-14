using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;

namespace ParkingTracker.Infrastructure.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The residents' card of the account over <c>/api/v1/me/card</c> (ADR-0043).
/// </summary>
internal sealed class CardClient : AccountResourceClient<CardDocument>, ICardClient
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CardClient"/> class.
	/// </summary>
	/// <param name="http">The client of the API.</param>
	public CardClient(HttpClient http)
		: base(http, "api/v1/me/card", AccountResourceJsonContext.Default.CardDocument)
	{
	}
	#endregion
}
