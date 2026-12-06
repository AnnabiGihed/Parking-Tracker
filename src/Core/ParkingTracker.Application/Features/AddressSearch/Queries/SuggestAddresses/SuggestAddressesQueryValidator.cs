using FluentValidation;

namespace ParkingTracker.Application.Features.AddressSearch.Queries.SuggestAddresses;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="SuggestAddressesQuery"/> whose trimmed text is shorter than <see cref="MinLength"/> or too long to be
///              an address, or that asks for no suggestion or too many.
/// </summary>
public sealed class SuggestAddressesQueryValidator : AbstractValidator<SuggestAddressesQuery>
{
	#region Constants
	/// <summary>
	/// The fewest characters, after trimming, before a suggestion is worth a request.
	/// </summary>
	public const int MinLength = 3;

	/// <summary>
	/// The longest text accepted, in characters.
	/// </summary>
	public const int MaxLength = 200;

	/// <summary>
	/// The most suggestions a query may ask for.
	/// </summary>
	public const int MaxLimit = 10;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SuggestAddressesQueryValidator"/> class.
	/// </summary>
	public SuggestAddressesQueryValidator()
	{
		RuleFor(query => query.Text)
			.Must(text => text is not null && text.Trim().Length >= MinLength)
			.Must(text => text is null || text.Trim().Length <= MaxLength);
		RuleFor(query => query.Limit).InclusiveBetween(1, MaxLimit);
	}
	#endregion
}
