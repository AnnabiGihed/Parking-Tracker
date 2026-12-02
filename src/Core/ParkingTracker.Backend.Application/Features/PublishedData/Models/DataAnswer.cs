namespace ParkingTracker.Backend.Application.Features.PublishedData.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What a data query answers when every dataset it drew from is fresh (architecture 5.5): the rows, the freshness of each
///              dataset used and the entity tag of the answer, a hash of the snapshots served, the moments they were verified and what
///              else decides the rows, so the same tag always means the same body.
/// </summary>
/// <typeparam name="TRow">The type of the rows.</typeparam>
/// <param name="Rows">The rows.</param>
/// <param name="Freshness">The freshness of each dataset the rows came from; every entry is fresh.</param>
/// <param name="EntityTag">The strong entity tag, quotes included.</param>
/// <param name="At">The moment the rows are valid at, for the queries that filter by time; <see langword="null"/> for the others.</param>
public sealed record DataAnswer<TRow>(IReadOnlyList<TRow> Rows, IReadOnlyList<FreshnessEntry> Freshness, string EntityTag, DateTimeOffset? At = null);
