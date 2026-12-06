using ParkingTracker.Domain.Features.AddressSearch.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.AddressSearch.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the address suggestions shown while the user types (ADR-0041). It is separate from <see cref="IAddressSearch"/>,
///              because the service behind a submitted search forbids autocomplete. Only the text typed leaves the phone, nothing that
///              identifies the user.
/// </summary>
public interface IAddressSuggestions
{
	#region Methods
	/// <summary>
	/// Suggests the addresses inside Brussels that start like a partial text.
	/// </summary>
	/// <param name="text">What the user typed so far.</param>
	/// <param name="limit">The most suggestions to return.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The suggestions, best first, empty when nothing matches; or a failure with a <c>Photon.*</c> code.</returns>
	Task<Result<IReadOnlyList<AddressMatch>>> SuggestAsync(string text, int limit, CancellationToken cancellationToken);
	#endregion
}
