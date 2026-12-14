using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.ChangePlaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to change one place of the own account on the current places document (ADR-0043), if the caller read the revision
///              it names. An account without a row has revision 0.
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
/// <param name="ExpectedRevision">The revision of the places document the change is based on; 0 for an account without a row.</param>
/// <param name="Change">The change to apply, validated before it is stored.</param>
public sealed record ChangePlacesCommand(Guid AccountId, long ExpectedRevision, PlacesChange Change) : ICommand<ChangePlacesResponse>;
