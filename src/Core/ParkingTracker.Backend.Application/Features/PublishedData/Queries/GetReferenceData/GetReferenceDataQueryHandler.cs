using System.Security.Cryptography;
using System.Text;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetReferenceDataQuery"/>: reads the five published reference sources of the region and answers them
///              together. Reference data never goes stale (ADR-0043), so no age check applies and every published entry is reported
///              fresh with the moment it was published; a municipality or sector source that was never published (the seeder has not
///              run) fails the whole answer as missing, never as an empty list. The vehicle makes are the exception: while they were
///              never published the answer carries an empty list and no entry for them, so the phone keeps working with only Other.
///              So are the low-emission zone rules: without them the answer carries none and the phone says it cannot tell.
///              The entity tag is the hash of the snapshot identifiers (a fixed marker for unpublished makes), so it changes exactly
///              when a source is published again.
/// </summary>
public sealed class GetReferenceDataQueryHandler : IQueryHandler<GetReferenceDataQuery, DataAnswer<ReferenceDataSet>>
{
	#region Constants
	/// <summary>
	/// How many bytes of the hash the entity tag keeps.
	/// </summary>
	private const int TagHashBytes = 16;

	/// <summary>
	/// What the entity tag hashes in place of a snapshot identifier while the vehicle makes were never published.
	/// </summary>
	private const string UnpublishedMarker = "none";
	#endregion

	#region Fields
	/// <summary>
	/// Reads the published rows.
	/// </summary>
	private readonly IPublishedDataReader reader;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetReferenceDataQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the published rows.</param>
	/// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
	public GetReferenceDataQueryHandler(IPublishedDataReader reader)
	{
		ArgumentNullException.ThrowIfNull(reader);
		this.reader = reader;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DataAnswer<ReferenceDataSet>>> Handle(GetReferenceDataQuery request, CancellationToken cancellationToken)
	{
		var query = new DataQuery(AreaCode.Region);
		var municipalities = await reader.ReadMunicipalitiesAsync(query, cancellationToken).ConfigureAwait(false);
		var citySectors = await reader.ReadCitySectorsAsync(query, cancellationToken).ConfigureAwait(false);
		var toleranceSectors = await reader.ReadToleranceSectorsAsync(query, cancellationToken).ConfigureAwait(false);
		var vehicleMakes = await reader.ReadVehicleMakesAsync(query, cancellationToken).ConfigureAwait(false);
		var zoneRules = await reader.ReadLowEmissionZoneRulesAsync(query, cancellationToken).ConfigureAwait(false);

		var entries = new List<(SourceKind Source, PublishedSource? Published)>
		{
			(SourceKind.Municipalities, PublishedOf(municipalities.Sources)),
			(SourceKind.CitySectors, PublishedOf(citySectors.Sources)),
			(SourceKind.ToleranceSectors, PublishedOf(toleranceSectors.Sources)),
		};
		var missing = entries.Where(entry => entry.Published is null).Select(entry => $"{entry.Source} {FreshnessStatus.Missing}").ToList();
		if (missing.Count > 0)
		{
			return Result.Failure<DataAnswer<ReferenceDataSet>>(PublishedDataErrors.Stale($"Parking data is out of date: {string.Join(", ", missing)}.")); // not-user-text: only the identifiers after the colon reach the answer; the sentence comes from ErrorTexts
		}

		var makesPublished = PublishedOf(vehicleMakes.Sources);
		var published = entries.Select(entry => (entry.Source, Published: entry.Published!)).ToList(); // none is null: the missing ones returned above
		if (makesPublished is not null)
		{
			published.Add((SourceKind.VehicleMakes, makesPublished));
		}

		var zonePublished = PublishedOf(zoneRules.Sources);
		if (zonePublished is not null)
		{
			published.Add((SourceKind.LowEmissionZoneRules, zonePublished));
		}

		var freshness = published.Select(entry => new FreshnessEntry(entry.Published.Area, entry.Source, entry.Published.VerifiedAtUtc, FreshnessStatus.Fresh)).ToList();
		var data = new ReferenceDataSet(municipalities.Rows, citySectors.Rows, toleranceSectors.Rows, vehicleMakes.Rows, RulesOf(zoneRules.Rows));
		var tagParts = published.Select(entry => entry.Published.SnapshotId.Value.ToString()).ToList();
		if (makesPublished is null)
		{
			tagParts.Add(UnpublishedMarker);
		}

		return new DataAnswer<ReferenceDataSet>([data], freshness, TagOf(tagParts));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Finds the published dataset a read came from.
	/// </summary>
	/// <param name="sources">The datasets the read drew from; at most one, since the reference data is published for the region only.</param>
	/// <returns>The dataset, or <see langword="null"/> when nothing is published.</returns>
	private static PublishedSource? PublishedOf(IReadOnlyList<PublishedSource> sources) => sources.Count > 0 ? sources[0] : null;

	/// <summary>
	/// Puts the published rows of the low-emission zone together.
	/// </summary>
	/// <param name="rows">The rows.</param>
	/// <returns>The rules with the day they were read, or <see langword="null"/> without rows.</returns>
	private static LowEmissionRules? RulesOf(IReadOnlyList<LowEmissionRuleEntry> rows)
	{
		return rows.Count == 0 ? null : new LowEmissionRules(rows[0].ReadOn, [.. rows.Select(row => row.Rule)]);
	}

	/// <summary>
	/// Builds the strong entity tag of the answer from the published snapshots.
	/// </summary>
	/// <param name="parts">The snapshot identifiers of the published sources, in a fixed order, then the marker when the vehicle makes are unpublished.</param>
	/// <returns>The tag, quoted.</returns>
	private static string TagOf(IEnumerable<string> parts)
	{
		var text = string.Join('|', parts);
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
		return $"\"{Convert.ToHexStringLower(hash.AsSpan(0, TagHashBytes))}\"";
	}
	#endregion
}
