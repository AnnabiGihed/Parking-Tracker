using ParkingTracker.Application.Features.AddressSearch.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.AddressSearch.Queries.SuggestAddresses;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="SuggestAddressesQuery"/>: asks the suggestion port for the typed text, trimmed, and returns every
///              suggestion, best first. Nothing found is a successful answer without a match; an unreachable service is a failure.
/// </summary>
public sealed class SuggestAddressesQueryHandler : IQueryHandler<SuggestAddressesQuery, SuggestAddressesResponse>
{
	#region Fields
	/// <summary>
	/// Port to the address suggestions.
	/// </summary>
	private readonly IAddressSuggestions suggestions;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SuggestAddressesQueryHandler"/> class.
	/// </summary>
	/// <param name="suggestions">Suggests the addresses.</param>
	public SuggestAddressesQueryHandler(IAddressSuggestions suggestions)
	{
		this.suggestions = suggestions;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<SuggestAddressesResponse>> Handle(SuggestAddressesQuery request, CancellationToken cancellationToken)
	{
		var matches = await suggestions.SuggestAsync(request.Text.Trim(), request.Limit, cancellationToken).ConfigureAwait(false);
		if (matches.IsFailure)
		{
			return Result.Failure<SuggestAddressesResponse>(matches.Error);
		}

		return Result.Success(new SuggestAddressesResponse(matches.Value));
	}
	#endregion
}
