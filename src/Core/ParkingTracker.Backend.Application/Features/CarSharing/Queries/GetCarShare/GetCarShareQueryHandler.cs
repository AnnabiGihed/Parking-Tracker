using System.Globalization;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Queries.GetCarShare;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Answers the role of the account and nothing about the other person. While the shared car is switched off, the owner
///              still sees the share and can stop it. The second person sees none: that account works on its own car then, and its
///              phone must too.
/// </summary>
public sealed class GetCarShareQueryHandler : IQueryHandler<GetCarShareQuery, CarShareResponse>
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

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetCarShareQueryHandler"/> class.
	/// </summary>
	/// <param name="shares">The shares.</param>
	/// <param name="settings">The setting of the shared car.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetCarShareQueryHandler(ICarShareRepository shares, ICarSharingSettings settings, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(shares);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(clock);
		this.shares = shares;
		this.settings = settings;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<CarShareResponse>> Handle(GetCarShareQuery request, CancellationToken cancellationToken)
	{
		var accountId = new UserAccountId(request.AccountId);
		var share = await shares.ReadByParticipantAsync(accountId, cancellationToken).ConfigureAwait(false);
		var isMember = share?.MemberId == accountId;
		if (share is null || (isMember && !settings.Enabled))
		{
			return new CarShareResponse(CarShareRoles.None, null, null);
		}

		if (share.MemberId is not null)
		{
			return new CarShareResponse(isMember ? CarShareRoles.Member : CarShareRoles.Owner, share.JoinedOn, null, share.RevisionBase?.ToString(CultureInfo.InvariantCulture));
		}

		return new CarShareResponse(CarShareRoles.None, null, share.HasOpenCode(clock.GetUtcNow()) ? share.CodeExpiresAt : null);
	}
	#endregion
}
