using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Commands.DeleteExpired;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to delete the occupied spaces that had no news for 72 hours (ADR-0054). The hourly job sends it and logs the number of
///              deleted rows; running it again changes nothing.
/// </summary>
public sealed record DeleteExpiredOccupiedSpacesCommand : ICommand<int>;
