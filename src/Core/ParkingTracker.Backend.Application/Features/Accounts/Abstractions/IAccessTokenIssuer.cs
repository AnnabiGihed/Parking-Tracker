using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.Accounts.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Port that issues the API's own short-lived access token for an account (ADR-0014).
/// </summary>
public interface IAccessTokenIssuer
{
	#region Methods
	/// <summary>
	/// Issues an access token whose subject is the account identifier and whose session claim is the family of the device session, so
	/// that a sign-out can tell which device the caller holds. The token of an account on the admin allow-list also carries the
	/// <c>role</c> claim <c>admin</c>, which is why the issuer is given the subject hash.
	/// </summary>
	/// <param name="accountId">The account the token is for.</param>
	/// <param name="subjectHash">The keyed hash of the Google subject of the account, which the admin allow-list is checked with.</param>
	/// <param name="familyId">The family of the device session the token belongs to.</param>
	/// <param name="now">The current moment, the start of the token's lifetime.</param>
	/// <returns>The signed token and its expiry.</returns>
	IssuedAccessToken Issue(UserAccountId accountId, SubjectHash subjectHash, Guid familyId, DateTimeOffset now);
	#endregion
}
