using System.Security.Cryptography;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The contribution ledger of ADR-0045 section 3: it remembers each contribution for 30 minutes from the moment the caller gives, under a keyed
///              hash of the account, so one driver counts once per segment and kind. The key is made when the process starts and is never stored,
///              so the hashes mean nothing after a restart and nobody can map one back to an account. Entries expire in the order they
///              were made, and the ledger refuses new contributions when it holds <see cref="MaximumEntries"/>, so its memory is bounded.
///              It is thread safe, writes nothing to disk and logs nothing.
/// </summary>
public sealed class ContributionLedger : IContributionLedger
{
	#region Constants
	/// <summary>
	/// The most entries the ledger holds. A full ledger counts nothing more until entries expire, which only loses counts and never invents one.
	/// </summary>
	public const int MaximumEntries = 100_000;

	/// <summary>
	/// The number of bytes of the key of the hash.
	/// </summary>
	private const int KeyLength = 32;
	#endregion

	#region Fields
	/// <summary>
	/// The key of the hash of the account, made at start and never stored.
	/// </summary>
	private readonly byte[] key = RandomNumberGenerator.GetBytes(KeyLength);

	/// <summary>
	/// Guards <see cref="live"/> and <see cref="expiries"/>.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The entries that have not expired.
	/// </summary>
	private readonly HashSet<LedgerEntry> live = [];

	/// <summary>
	/// The entries in the order they were made, with the moment each expires; all share one lifetime, so the oldest is always first.
	/// </summary>
	private readonly Queue<(LedgerEntry Entry, DateTimeOffset ExpiresAt)> expiries = new();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ContributionLedger"/> class, with a key of its own.
	/// </summary>
	public ContributionLedger()
	{
	}
	#endregion

	#region IContributionLedger Implementation
	/// <inheritdoc />
	public bool TryRecord(Guid accountId, string segmentKey, ContributionKind kind, DateTimeOffset now)
	{
		ArgumentException.ThrowIfNullOrEmpty(segmentKey);
		var entry = new LedgerEntry(HashOf(accountId), segmentKey, kind);
		lock (gate)
		{
			Expire(now);
			if (live.Count >= MaximumEntries || !live.Add(entry))
			{
				return false;
			}

			expiries.Enqueue((entry, now + AvailabilityThresholds.LedgerWindow));
			return true;
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Hashes an account identifier under the key of this process.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <returns>The HMAC-SHA-256 of the identifier, in hexadecimal.</returns>
	private string HashOf(Guid accountId)
	{
		return Convert.ToHexString(HMACSHA256.HashData(key, accountId.ToByteArray()));
	}

	/// <summary>
	/// Forgets the entries whose time has come; the caller holds the lock.
	/// </summary>
	/// <param name="now">The current moment.</param>
	private void Expire(DateTimeOffset now)
	{
		while (expiries.TryPeek(out var oldest) && oldest.ExpiresAt <= now)
		{
			_ = expiries.Dequeue();
			_ = live.Remove(oldest.Entry);
		}
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One remembered contribution: the keyed hash of the account, the segment and the kind. It lives in memory only.
	/// </summary>
	/// <param name="AccountHash">The keyed hash of the account.</param>
	/// <param name="SegmentKey">The key of the segment.</param>
	/// <param name="Kind">The kind of the contribution.</param>
	private readonly record struct LedgerEntry(string AccountHash, string SegmentKey, ContributionKind Kind);
	#endregion
}
