using ParkingTracker.Backend.Application.Features.Administration.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.GetSourceHealth;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks how each upstream service behaved over the last days: the success rate and the median duration of its fetches.
/// </summary>
/// <param name="Days">The number of days to look back, from 1 to <see cref="GetSourceHealthQueryValidator.MaximumDays"/>.</param>
public sealed record GetSourceHealthQuery(int Days = 30) : IQuery<IReadOnlyList<SourceHealthEntry>>;
