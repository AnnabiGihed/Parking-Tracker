using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Application.Features.AddressSearch.Queries.SuggestAddresses;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the addresses to suggest while the user is still typing in the search bar.
/// </summary>
/// <param name="Text">What the user typed so far.</param>
/// <param name="Limit">The most suggestions to return; <see cref="DefaultLimit"/> when not given.</param>
public sealed record SuggestAddressesQuery(string Text, int Limit = SuggestAddressesQuery.DefaultLimit) : IQuery<SuggestAddressesResponse>
{
	#region Constants
	/// <summary>
	/// The number of suggestions asked for when the caller gives none.
	/// </summary>
	public const int DefaultLimit = 5;
	#endregion
}
