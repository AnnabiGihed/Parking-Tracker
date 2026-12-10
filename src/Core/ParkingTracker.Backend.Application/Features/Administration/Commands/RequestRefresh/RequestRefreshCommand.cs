using System.Security.Cryptography;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.RequestRefresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for a refresh job of an area to run now, whatever its schedule. It is idempotent on the identifier the caller
///              chose (<see cref="IIdempotentCommand"/>): Pivot's inbox records the identifier once the request succeeded, so a
///              repeat of the same request, for example a retry after a lost answer, answers success and starts nothing a second
///              time. The key also holds the account, so two admins who happen to send the same identifier never collide.
/// </summary>
/// <param name="AccountId">The account of the admin who asks.</param>
/// <param name="RequestId">The identifier the caller chose for this request; a repeat carries the same one.</param>
/// <param name="AreaCode">The code of the area.</param>
/// <param name="Job">The refresh job.</param>
public sealed record RequestRefreshCommand(Guid AccountId, Guid RequestId, string AreaCode, RefreshJob Job) : ICommand, IIdempotentCommand
{
	#region Properties
	/// <summary>
	/// Gets the key of the inbox: the account and the identifier of the request, hashed into one value.
	/// </summary>
	public Guid IdempotencyKey => new(SHA256.HashData([.. AccountId.ToByteArray(), .. RequestId.ToByteArray()]).AsSpan(0, 16));
	#endregion
}
