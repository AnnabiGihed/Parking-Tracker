using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that encrypts and decrypts the documents of the account resources with the server's profile key (ADR-0043). The
///              purpose of the resource, the account, the revision and the schema version are authenticated with the document, so a
///              payload moved to another resource, account, revision or schema version is refused.
/// </summary>
public interface IAccountResourceCipher
{
	#region Methods
	/// <summary>
	/// Encrypts a document under the current key.
	/// </summary>
	/// <param name="purpose">The purpose of the resource, for example <c>card</c>.</param>
	/// <param name="accountId">The account the document belongs to.</param>
	/// <param name="revision">The revision the document is written under.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="plaintext">The plain document.</param>
	/// <returns>The key identifier and the encrypted bytes.</returns>
	/// <exception cref="ArgumentException"><paramref name="purpose"/> is not a known purpose, or <paramref name="plaintext"/> is empty or larger than 32 KB.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="accountId"/> is <see langword="null"/>.</exception>
	EncryptedProfile Encrypt(string purpose, UserAccountId accountId, long revision, int schemaVersion, ReadOnlySpan<byte> plaintext);

	/// <summary>
	/// Decrypts a stored document with the key that encrypted it.
	/// </summary>
	/// <param name="purpose">The purpose of the resource the row belongs to.</param>
	/// <param name="accountId">The account the document belongs to.</param>
	/// <param name="revision">The revision the row is stored under.</param>
	/// <param name="schemaVersion">The schema version stored with the row.</param>
	/// <param name="encrypted">The stored key identifier and encrypted bytes.</param>
	/// <returns>The plain document, or a failure when the key is not configured or the bytes are not the document of this purpose, account and revision.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="accountId"/> or <paramref name="encrypted"/> is <see langword="null"/>.</exception>
	Result<byte[]> Decrypt(string purpose, UserAccountId accountId, long revision, int schemaVersion, EncryptedProfile encrypted);
	#endregion
}
