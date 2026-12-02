using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.AbandonRunningRefreshRuns;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to mark every refresh run that is still running as abandoned. The jobs host sends it once at start-up, before
///              its scheduler starts: a run that is still running then belongs to a host that stopped. The answer is the number of
///              runs that were abandoned.
/// </summary>
public sealed record AbandonRunningRefreshRunsCommand : ICommand<int>;
