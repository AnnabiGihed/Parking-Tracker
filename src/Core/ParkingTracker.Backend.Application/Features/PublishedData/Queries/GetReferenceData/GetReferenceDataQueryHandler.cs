using System.Security.Cryptography;
using System.Text;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetReferenceDataQuery"/>: reads the three published reference sources of the region and answers them
///              together. Reference data never goes stale (ADR-0043), so no age check applies and every entry is reported fresh with
///              the moment it was published; a source that was never published (the seeder has not run) fails the whole answer as
///              missing, never as an empty list. The entity tag is the hash of the three snapshot identifiers, so it changes exactly
///              when a source is published again.
/// </summary>
public sealed class GetReferenceDataQueryHandler : IQueryHandler<GetReferenceDataQuery, DataAnswer<ReferenceDataSet>>
{
	#region Constants
	/// <summary>
	/// How many bytes of the hash the entity tag keeps.
	/// </summary>
	private const int TagHashBytes = 16;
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

		var published = entries.Select(entry => (entry.Source, Published: entry.Published!)).ToList(); // none is null: the missing ones returned above
		var freshness = published.Select(entry => new FreshnessEntry(entry.Published.Area, entry.Source, entry.Published.VerifiedAtUtc, FreshnessStatus.Fresh)).ToList();
		var data = new ReferenceDataSet(municipalities.Rows, citySectors.Rows, toleranceSectors.Rows);
		return new DataAnswer<ReferenceDataSet>([data], freshness, TagOf(published.Select(entry => entry.Published)));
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
	/// Builds the strong entity tag of the answer from the published snapshots.
	/// </summary>
	/// <param name="published">The three published sources, in a fixed order.</param>
	/// <returns>The tag, quoted.</returns>
	private static string TagOf(IEnumerable<PublishedSource> published)
	{
		var text = string.Join('|', published.Select(source => source.SnapshotId.Value));
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
		return $"\"{Convert.ToHexStringLower(hash.AsSpan(0, TagHashBytes))}\"";
	}
	#endregion
}
