using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.ValueObjects;
using Pivot.Framework.Domain.Repositories;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the shared cars (ADR-0058). A share has the identifier of its owner, so <c>FindByIdAsync</c> with that
///              identifier finds it. Changes are staged and applied when the unit of work saves; removing a share is a hard delete.
/// </summary>
public interface ICarShareRepository : IAsyncCommandRepository<CarShare, UserAccountId>
{
	#region Methods
	/// <summary>
	/// Finds the share in which an account is the second person, to change it.
	/// </summary>
	/// <param name="memberId">The second person.</param>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>The share, or <see langword="null"/>.</returns>
	Task<CarShare?> FindByMemberAsync(UserAccountId memberId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds the share that a code opens, to change it. An expired code is still found; the share refuses it.
	/// </summary>
	/// <param name="codeHash">The hash of the code.</param>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>The share, or <see langword="null"/>.</returns>
	Task<CarShare?> FindByCodeHashAsync(ShareCodeHash codeHash, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the share of an account as the database holds it now, past what this request read before: the one it is the second
	/// person of, otherwise its own. The result is not tracked, so changes to it are not saved.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>The share, or <see langword="null"/>.</returns>
	Task<CarShare?> ReadByParticipantAsync(UserAccountId accountId, CancellationToken cancellationToken = default);
	#endregion
}
