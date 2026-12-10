using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.ListRefreshRuns;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for one page of the refresh runs, newest first, optionally narrowed to an area, a status and the period the runs
///              started in.
/// </summary>
/// <param name="Area">The code of the area, or <see langword="null"/> for every area.</param>
/// <param name="Status">The status of the runs, or <see langword="null"/> for every status.</param>
/// <param name="From">The earliest start, inclusive, or <see langword="null"/>.</param>
/// <param name="To">The latest start, exclusive, or <see langword="null"/>.</param>
/// <param name="Page">The number of the page, from 1.</param>
public sealed record ListRefreshRunsQuery(string? Area, RunStatus? Status, DateTimeOffset? From, DateTimeOffset? To, int Page = 1) : IQuery<PagedResult<RunSummary>>;
