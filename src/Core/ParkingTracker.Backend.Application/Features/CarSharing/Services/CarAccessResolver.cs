using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Finds the car an account works on (ADR-0058), from the database as it is now.
/// </summary>
public sealed class CarAccessResolver
{
	#region Fields
	/// <summary>
	/// The shares.
	/// </summary>
	private readonly ICarShareRepository shares;

	/// <summary>
	/// The setting of the shared car.
	/// </summary>
	private readonly ICarSharingSettings settings;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarAccessResolver"/> class.
	/// </summary>
	/// <param name="shares">The shares.</param>
	/// <param name="settings">The setting of the shared car.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CarAccessResolver(ICarShareRepository shares, ICarSharingSettings settings)
	{
		ArgumentNullException.ThrowIfNull(shares);
		ArgumentNullException.ThrowIfNull(settings);
		this.shares = shares;
		this.settings = settings;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Finds the car of an account. While the shared car is switched off every account has its own, and no share is read.
	/// </summary>
	/// <param name="accountId">The calling account.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the access.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="accountId"/> is <see langword="null"/>.</exception>
	public async Task<CarAccess> ResolveAsync(UserAccountId accountId, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		var share = settings.Enabled ? await shares.ReadByParticipantAsync(accountId, cancellationToken).ConfigureAwait(false) : null;
		return share?.MemberId is null
			? new CarAccess(accountId, 0, false, false)
			: ToAccess(accountId, share);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gives the access of one of the two people of a shared car.
	/// </summary>
	/// <param name="accountId">The calling account.</param>
	/// <param name="share">The share, which has a member.</param>
	/// <returns>The access.</returns>
	private static CarAccess ToAccess(UserAccountId accountId, CarShare share)
	{
		return share.MemberId == accountId
			? new CarAccess(share.Id, share.RevisionBase!.Value, true, true)
			: new CarAccess(accountId, 0, false, true);
	}
	#endregion
}
