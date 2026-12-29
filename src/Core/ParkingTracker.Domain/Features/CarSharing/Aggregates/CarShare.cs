using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using ParkingTracker.Domain.Features.CarSharing.ValueObjects;
using Pivot.Framework.Domain.Primitives;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CarSharing.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The sharing of one account's parked car with one other account (ADR-0058), kept in <c>car_shares</c> under the
///              identifier of the owner, so an owner has at most one. It first holds the hash of a code, valid once and for a short
///              time; joining with it replaces the code by the member. Stopping the sharing removes it. The member works on the
///              owner's parking session and sees its revisions raised by a number drawn at the join, so that a revision of the
///              member's own car never matches the owner's. That an account is not member here and owner or member elsewhere is
///              checked by the application, which alone sees the other shares. The aggregate holds no clock, and dispatches no
///              domain event.
/// </summary>
public sealed class CarShare : LightweightAggregateRoot<UserAccountId>
{
	#region Constants
	/// <summary>
	/// The step of <see cref="RevisionBase"/>: 2^31, above any revision one car reaches.
	/// </summary>
	public const long RevisionBaseStep = 1L << 31;
	#endregion

	#region Static Instances
	/// <summary>
	/// How long a code can be used after it was made.
	/// </summary>
	public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);
	#endregion

	#region Properties
	/// <summary>
	/// Gets the second person, or <see langword="null"/> while the car only has a code.
	/// </summary>
	public UserAccountId? MemberId { get; private set; }

	/// <summary>
	/// Gets the hash of the open code, or <see langword="null"/> once it was used.
	/// </summary>
	public ShareCodeHash? CodeHash { get; private set; }

	/// <summary>
	/// Gets the moment from which the open code is refused, or <see langword="null"/> without a code.
	/// </summary>
	public DateTimeOffset? CodeExpiresAt { get; private set; }

	/// <summary>
	/// Gets the number added to the revisions the member sees, or <see langword="null"/> without a member.
	/// </summary>
	public long? RevisionBase { get; private set; }

	/// <summary>
	/// Gets the day the member joined, or <see langword="null"/> without a member.
	/// </summary>
	public DateOnly? JoinedOn { get; private set; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShare"/> class for the persistence layer.
	/// </summary>
	private CarShare()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CarShare"/> class.
	/// </summary>
	/// <param name="ownerId">The account whose car is shared.</param>
	private CarShare(UserAccountId ownerId)
		: base(ownerId)
	{
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Starts to share an account's car with a code.
	/// </summary>
	/// <param name="ownerId">The account whose car is shared.</param>
	/// <param name="codeHash">The hash of the code.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>The share, open for <see cref="CodeLifetime"/>.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static CarShare Offer(UserAccountId ownerId, ShareCodeHash codeHash, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(ownerId);
		ArgumentNullException.ThrowIfNull(codeHash);
		var share = new CarShare(ownerId);
		share.OpenCode(codeHash, now);
		return share;
	}
	#endregion

	#region Domain Behaviours
	/// <summary>
	/// Tells whether a code is open: made, not used and not expired.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <returns><see langword="true"/> when the code can still be used.</returns>
	public bool HasOpenCode(DateTimeOffset now) => CodeHash is not null && now < CodeExpiresAt;

	/// <summary>
	/// Replaces the code, so that an earlier one stops working.
	/// </summary>
	/// <param name="codeHash">The hash of the new code.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>Success, or <see cref="CarShareErrors.AlreadyShared"/> when the car has a member.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="codeHash"/> is <see langword="null"/>.</exception>
	public Result ReplaceCode(ShareCodeHash codeHash, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(codeHash);
		if (MemberId is not null)
		{
			return Result.Failure(CarShareErrors.AlreadyShared);
		}

		OpenCode(codeHash, now);
		return Result.Success();
	}

	/// <summary>
	/// Lets the second person in with the open code, which this uses up.
	/// </summary>
	/// <param name="memberId">The second person.</param>
	/// <param name="revisionBase">A random positive multiple of <see cref="RevisionBaseStep"/>.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>
	/// Success, or <see cref="CarShareErrors.CodeInvalid"/> without an open code, <see cref="CarShareErrors.OwnCode"/> for the owner
	/// and <see cref="CarShareErrors.RevisionBaseInvalid"/> for another number.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="memberId"/> is <see langword="null"/>.</exception>
	public Result Join(UserAccountId memberId, long revisionBase, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(memberId);
		if (!HasOpenCode(now))
		{
			return Result.Failure(CarShareErrors.CodeInvalid);
		}

		if (memberId == Id)
		{
			return Result.Failure(CarShareErrors.OwnCode);
		}

		if (revisionBase <= 0 || revisionBase % RevisionBaseStep != 0)
		{
			return Result.Failure(CarShareErrors.RevisionBaseInvalid);
		}

		MemberId = memberId;
		RevisionBase = revisionBase;
		JoinedOn = DateOnly.FromDateTime(now.UtcDateTime);
		CodeHash = null;
		CodeExpiresAt = null;
		return Result.Success();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Keeps a code and the moment it stops working.
	/// </summary>
	/// <param name="codeHash">The hash of the code.</param>
	/// <param name="now">The current moment.</param>
	private void OpenCode(ShareCodeHash codeHash, DateTimeOffset now)
	{
		CodeHash = codeHash;

		// Npgsql writes timestamptz in UTC only.
		CodeExpiresAt = now.ToUniversalTime() + CodeLifetime;
	}
	#endregion
}
