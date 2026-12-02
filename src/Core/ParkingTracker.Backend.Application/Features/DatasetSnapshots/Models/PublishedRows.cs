namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The answer of a read of published parking data: the rows of the published snapshots only, and the published datasets
///              they came from. A dataset that matched the query but has no row inside the box still appears in
///              <see cref="Sources"/>, so the caller can tell "nothing here" from "no published data": an area without a published
///              dataset does not appear at all.
/// </summary>
/// <typeparam name="TRow">The type of the rows.</typeparam>
/// <param name="Rows">The rows, in the order of their snapshot and position.</param>
/// <param name="Sources">The published datasets that were read, ordered by area code.</param>
/// <param name="Exceeded"><see langword="true"/> when the query had a row limit and more rows matched; <paramref name="Rows"/> then holds the first rows up to the limit.</param>
public sealed record PublishedRows<TRow>(IReadOnlyList<TRow> Rows, IReadOnlyList<PublishedSource> Sources, bool Exceeded = false);
