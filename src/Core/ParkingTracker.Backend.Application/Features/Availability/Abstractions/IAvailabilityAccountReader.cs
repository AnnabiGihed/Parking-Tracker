using ParkingTracker.Backend.Application.Features.Availability.Models;

namespace ParkingTracker.Backend.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that reads, from the accounts and their stored consent, what spot availability needs to know of an account (ADR-0045
///              sections 3, 4 and 6). It is read only and returns no account next to a segment: a contributor is read before the event
///              is looked at, and the activity count is one number for the whole region.
/// </summary>
public interface IAvailabilityAccountReader
{
	#region Methods
	/// <summary>
	/// Reads the consent and the creation day of an account.
	/// </summary>
	/// <param name="accountId">The identifier of the account.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the contributor, or <see langword="null"/> when the account does not exist.</returns>
	Task<AvailabilityContributor?> FindContributorAsync(Guid accountId, CancellationToken cancellationToken);

	/// <summary>
	/// Counts the accounts that consent to share and were seen since a day.
	/// </summary>
	/// <param name="since">The first day of the activity window, inclusive.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the number of accounts.</returns>
	Task<int> CountOptedInSeenSinceAsync(DateOnly since, CancellationToken cancellationToken);
	#endregion
}
