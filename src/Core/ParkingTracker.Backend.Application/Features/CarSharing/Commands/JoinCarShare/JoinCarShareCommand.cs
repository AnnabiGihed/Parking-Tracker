using ParkingTracker.Contracts.Features.CarSharing;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Commands.JoinCarShare;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Joins the car of the account that made a code.
/// </summary>
/// <param name="AccountId">The joining account.</param>
/// <param name="Code">The code as it was typed.</param>
public sealed record JoinCarShareCommand(Guid AccountId, string Code) : ICommand<CarShareResponse>
{
	#region Overrides
	/// <summary>
	/// Names the command without the code, which never belongs in a log.
	/// </summary>
	/// <returns>The name of the command.</returns>
	public override string ToString() => nameof(JoinCarShareCommand);
	#endregion
}
