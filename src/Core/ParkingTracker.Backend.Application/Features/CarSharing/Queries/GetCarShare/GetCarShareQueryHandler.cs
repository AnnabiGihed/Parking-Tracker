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
/// Purpose     : Answers the role of the account and nothing about the other person. A share is shown also while the shared car is
///              switched off, so that it can be stopped.
/// </summary>
public sealed class GetCarShareQueryHandler : IQueryHandler<GetCarShareQuery, CarShareResponse>
{
	#region Fields
	/// <summary>
	/// The shares.
	/// </summary>
	private readonly ICarShareRepository shares;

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
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetCarShareQueryHandler(ICarShareRepository shares, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(shares);
		ArgumentNullException.ThrowIfNull(clock);
		this.shares = shares;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<CarShareResponse>> Handle(GetCarShareQuery request, CancellationToken cancellationToken)
	{
		var accountId = new UserAccountId(request.AccountId);
		var share = await shares.ReadByParticipantAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (share is null)
		{
			return new CarShareResponse(CarShareRoles.None, null, null);
		}

		if (share.MemberId is not null)
		{
			return new CarShareResponse(share.MemberId == accountId ? CarShareRoles.Member : CarShareRoles.Owner, share.JoinedOn, null, share.RevisionBase?.ToString(CultureInfo.InvariantCulture));
		}

		return new CarShareResponse(CarShareRoles.None, null, share.HasOpenCode(clock.GetUtcNow()) ? share.CodeExpiresAt : null);
	}
	#endregion
}
