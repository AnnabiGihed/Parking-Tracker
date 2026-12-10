using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns rows that were read from published datasets into an answer, or refuses them (architecture 3.3, 5.3): it evaluates
///              the freshness of every dataset the rows came from at the moment of the request with the default policy of the
///              domain, and any dataset that is stale, failing or missing makes the whole answer the stale error, so no handler can
///              serve rows without having asked. A read that found no published dataset at all is missing data, not an empty answer.
///              A fresh answer gets a strong entity tag from the snapshots served, the moments they were verified and the part of the
///              query that decides the rows.
///              A municipal box answer (zones, spaces, mailles, address points) checks exactly the areas whose outline the box
///              touches: the published outlines must be fresh, and every touched area must have a fresh dataset of the source, so a
///              touched area that never published it makes the answer stale. An area the box does not touch never counts. A box
///              outside the region touches no area and is answered with no rows. The outlines are part of the freshness entries and of
///              the entity tag.
/// </summary>
public sealed class PublishedDataComposer
{
	#region Constants
	/// <summary>
	/// The number of bytes of the hash the entity tag is made of: 128 bits, enough to tell two answers apart.
	/// </summary>
	private const int TagHashBytes = 16;
	#endregion

	#region Fields
	/// <summary>
	/// The coverage areas, which decide the freshness of their datasets.
	/// </summary>
	private readonly ICoverageAreaRepository areas;

	/// <summary>
	/// The clock the freshness is measured at.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishedDataComposer"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="clock">The clock the freshness is measured at.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public PublishedDataComposer(ICoverageAreaRepository areas, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(clock);
		this.areas = areas;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Checks the freshness of the datasets a read drew from and builds the answer.
	/// </summary>
	/// <typeparam name="TRow">The type of the rows.</typeparam>
	/// <param name="source">The source that was read.</param>
	/// <param name="read">The datasets that were read.</param>
	/// <param name="rows">The rows to answer with, after any filter the handler applied.</param>
	/// <param name="variant">The part of the query, besides the datasets, that decides the rows: the box, the code, the moment.</param>
	/// <param name="at">The moment the rows are valid at, or <see langword="null"/> for a query without one.</param>
	/// <param name="cancellationToken">Cancels the read of the areas.</param>
	/// <returns>The answer, or the stale error naming what is not fresh.</returns>
	public async Task<Result<DataAnswer<TRow>>> ComposeAsync<TRow>(
		SourceKind source,
		IReadOnlyList<PublishedSource> read,
		IReadOnlyList<TRow> rows,
		string variant,
		DateTimeOffset? at,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(read);
		ArgumentNullException.ThrowIfNull(rows);
		ArgumentNullException.ThrowIfNull(variant);
		if (read.Count == 0)
		{
			return Result.Failure<DataAnswer<TRow>>(PublishedDataErrors.Stale($"Parking data is out of date: {source} {FreshnessStatus.Missing}.")); // not-user-text: only the identifiers after the colon reach the answer; the sentence comes from ErrorTexts
		}

		var knownAreas = (await areas.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(area => area.Code);
		var now = clock.GetUtcNow();
		var freshness = read.Select(dataset => Evaluate(source, dataset, knownAreas, now)).ToList();
		var notFresh = freshness.Where(entry => entry.Status != FreshnessStatus.Fresh).ToList();
		if (notFresh.Count > 0)
		{
			var names = string.Join(", ", notFresh.Select(entry => $"{entry.Area} {entry.Source} {entry.Status}"));
			return Result.Failure<DataAnswer<TRow>>(PublishedDataErrors.Stale($"Parking data is out of date: {names}.")); // not-user-text: only the identifiers after the colon reach the answer; the sentence comes from ErrorTexts
		}

		return new DataAnswer<TRow>(rows, freshness, TagOf(read, variant), at);
	}

	/// <summary>
	/// Checks the freshness of the outlines and of the touched areas, and builds the answer of a municipal box query.
	/// </summary>
	/// <typeparam name="TRow">The type of the rows.</typeparam>
	/// <param name="source">The municipal source that was read.</param>
	/// <param name="touched">The areas the box touches and the outlines that told so.</param>
	/// <param name="read">The datasets that were read, one per touched area that published the source.</param>
	/// <param name="rows">The rows to answer with.</param>
	/// <param name="variant">The part of the query, besides the datasets, that decides the rows.</param>
	/// <param name="cancellationToken">Cancels the read of the areas.</param>
	/// <returns>The answer, or the stale error naming what is not fresh; an answer without rows when the box touches no area.</returns>
	public async Task<Result<DataAnswer<TRow>>> ComposeForAreasAsync<TRow>(
		SourceKind source,
		TouchedAreas touched,
		IReadOnlyList<PublishedSource> read,
		IReadOnlyList<TRow> rows,
		string variant,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(touched);
		ArgumentNullException.ThrowIfNull(read);
		ArgumentNullException.ThrowIfNull(rows);
		ArgumentNullException.ThrowIfNull(variant);
		if (touched.Outlines is null)
		{
			return Result.Failure<DataAnswer<TRow>>(PublishedDataErrors.Stale($"Parking data is out of date: {SourceKind.AreaOutlines} {FreshnessStatus.Missing}.")); // not-user-text: only the identifiers after the colon reach the answer; the sentence comes from ErrorTexts
		}

		var knownAreas = (await areas.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(area => area.Code);
		var now = clock.GetUtcNow();
		var served = new List<PublishedSource> { touched.Outlines };
		var freshness = new List<FreshnessEntry> { Evaluate(SourceKind.AreaOutlines, touched.Outlines, knownAreas, now) };
		foreach (var area in touched.Areas)
		{
			var dataset = read.FirstOrDefault(found => found.Area == area);
			if (dataset is null)
			{
				freshness.Add(new FreshnessEntry(area, source, null, FreshnessStatus.Missing));
				continue;
			}

			served.Add(dataset);
			freshness.Add(Evaluate(source, dataset, knownAreas, now));
		}

		var notFresh = freshness.Where(entry => entry.Status != FreshnessStatus.Fresh).ToList();
		if (notFresh.Count > 0)
		{
			var names = string.Join(", ", notFresh.Select(entry => $"{entry.Area} {entry.Source} {entry.Status}"));
			return Result.Failure<DataAnswer<TRow>>(PublishedDataErrors.Stale($"Parking data is out of date: {names}.")); // not-user-text: only the identifiers after the colon reach the answer; the sentence comes from ErrorTexts
		}

		return new DataAnswer<TRow>(touched.Areas.Count == 0 ? [] : rows, freshness, TagOf(served, variant), null);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Evaluates the freshness of one dataset that was read.
	/// </summary>
	/// <param name="source">The source of the dataset.</param>
	/// <param name="dataset">The dataset.</param>
	/// <param name="knownAreas">The coverage areas by code.</param>
	/// <param name="now">The moment of the request.</param>
	/// <returns>The freshness entry; missing when the area is not known any more.</returns>
	private static FreshnessEntry Evaluate(SourceKind source, PublishedSource dataset, Dictionary<AreaCode, CoverageArea> knownAreas, DateTimeOffset now)
	{
		var status = knownAreas.TryGetValue(dataset.Area, out var area)
			? area.GetFreshness(source, now, FreshnessPolicy.Default).Status
			: FreshnessStatus.Missing;
		return new FreshnessEntry(dataset.Area, source, dataset.VerifiedAtUtc, status);
	}

	/// <summary>
	/// Computes the strong entity tag of an answer.
	/// </summary>
	/// <param name="read">The datasets the rows came from.</param>
	/// <param name="variant">The part of the query that decides the rows.</param>
	/// <returns>The hash in quotes.</returns>
	private static string TagOf(IReadOnlyList<PublishedSource> read, string variant)
	{
		var text = new StringBuilder();
		foreach (var dataset in read)
		{
			_ = text.Append(dataset.Area.Value).Append(':').Append(dataset.SnapshotId.Value).Append(':').Append(dataset.VerifiedAtUtc.Ticks.ToString(CultureInfo.InvariantCulture)).Append('|');
		}

		_ = text.Append(variant);
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()));
		return $"\"{Convert.ToHexStringLower(hash.AsSpan(0, TagHashBytes))}\"";
	}
	#endregion
}
