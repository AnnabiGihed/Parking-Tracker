using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the application needs from every encrypted account resource without knowing which one it is: the purpose its
///              cipher binds the payload to, and the creation of its first row. It lets one store serve the card, the places and the
///              parking session.
/// </summary>
/// <typeparam name="TSelf">The resource itself.</typeparam>
public interface IEncryptedAccountResource<TSelf>
	where TSelf : EncryptedAccountResource, IEncryptedAccountResource<TSelf>
{
	#region Methods
	/// <summary>
	/// Gets the purpose of the resource in the associated data of its cipher: <c>card</c>, <c>places</c> or <c>parking-session</c>.
	/// </summary>
	/// <returns>The purpose.</returns>
	static abstract string GetPurpose();

	/// <summary>
	/// Creates the first row of an account at revision 1; the document must have been encrypted under revision 1.
	/// </summary>
	/// <param name="accountId">The account the resource belongs to.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document.</param>
	/// <param name="today">The day of the write.</param>
	/// <returns>The resource, or a failure when the schema version is below 1.</returns>
	static abstract Result<TSelf> Create(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today);
	#endregion
}
