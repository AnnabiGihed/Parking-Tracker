using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Contracts.Features.ParkingData.OfficialDocuments;
using ParkingTracker.Contracts.Features.ReferenceData;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Tolerances;

namespace ParkingTracker.ApiService.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the reference data of the domain into the transport records of the v1 contract. The lists keep their order.
///              The flag that says what an empty side cell means is not sent: it follows from the list a street sits in, as
///              <see cref="ReferenceStreetResponse"/> says.
/// </summary>
internal static class ReferenceDataMapper
{
	#region Public Methods
	/// <summary>
	/// Maps the reference data with the moment each source was published.
	/// </summary>
	/// <param name="data">The reference data.</param>
	/// <param name="published">The freshness entries of the answer, one per published source (the vehicle makes may have none).</param>
	/// <returns>The transport record.</returns>
	/// <exception cref="InvalidOperationException">An entry of one of the three required sources is missing or has no moment.</exception>
	public static ReferenceDataResponse ToResponse(ReferenceDataSet data, IReadOnlyList<FreshnessEntry> published)
	{
		return new ReferenceDataResponse(
			[.. data.Municipalities.Select(ToResponse)],
			[.. data.CitySectors.Select(ToResponse)],
			[.. data.ToleranceSectors.Select(ToResponse)],
			[.. data.VehicleMakes.Select(make => new ReferenceVehicleMakeResponse(make.Code, make.Name))],
			new ReferenceDataAsOfResponse(
				PublishedAt(published, SourceKind.Municipalities),
				PublishedAt(published, SourceKind.CitySectors),
				PublishedAt(published, SourceKind.ToleranceSectors),
				PublishedAtOrNull(published, SourceKind.VehicleMakes),
				PublishedAtOrNull(published, SourceKind.LowEmissionZoneRules)),
			data.LowEmissionZone is { } zone ? ToResponse(zone) : null);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Finds when a source was published.
	/// </summary>
	/// <param name="published">The freshness entries of the answer.</param>
	/// <param name="source">The source.</param>
	/// <returns>The moment, in UTC.</returns>
	/// <exception cref="InvalidOperationException">The entry is missing or has no moment.</exception>
	private static DateTimeOffset PublishedAt(IReadOnlyList<FreshnessEntry> published, SourceKind source)
	{
		var moment = published.FirstOrDefault(entry => entry.Source == source)?.VerifiedAtUtc
			?? throw new InvalidOperationException($"The reference data answer has no moment for {source}.");
		return new DateTimeOffset(DateTime.SpecifyKind(moment, DateTimeKind.Utc));
	}

	/// <summary>
	/// Finds when a source was published, for a source that may never have been.
	/// </summary>
	/// <param name="published">The freshness entries of the answer.</param>
	/// <param name="source">The source.</param>
	/// <returns>The moment, in UTC, or <see langword="null"/> when the source has no entry.</returns>
	private static DateTimeOffset? PublishedAtOrNull(IReadOnlyList<FreshnessEntry> published, SourceKind source)
	{
		return published.Any(entry => entry.Source == source) ? PublishedAt(published, source) : null;
	}

	/// <summary>
	/// Maps the rules of the low-emission zone.
	/// </summary>
	/// <param name="zone">The rules.</param>
	/// <returns>The transport record.</returns>
	private static ReferenceLowEmissionZoneResponse ToResponse(LowEmissionRules zone)
	{
		return new ReferenceLowEmissionZoneResponse(
			zone.ReadOn,
			[.. zone.Rules.Select(rule => new ReferenceLowEmissionRuleResponse(rule.FuelGroup.ToString(), rule.Step.ToString(), rule.Allowed, rule.LastAllowedDay))]);
	}

	/// <summary>
	/// Maps a municipality.
	/// </summary>
	/// <param name="municipality">The municipality.</param>
	/// <returns>The transport record.</returns>
	private static ReferenceMunicipalityResponse ToResponse(Municipality municipality)
	{
		return new ReferenceMunicipalityResponse(
			municipality.Id,
			municipality.Name,
			municipality.NameNl,
			municipality.Mu,
			municipality.Kind.ToString(),
			municipality.Prefixes,
			municipality.Lims,
			municipality.NoteKey);
	}

	/// <summary>
	/// Maps a sector.
	/// </summary>
	/// <param name="sector">The sector.</param>
	/// <returns>The transport record.</returns>
	private static ReferenceSectorResponse ToResponse(SectorDefinition sector)
	{
		return new ReferenceSectorResponse(
			sector.Id,
			sector.Name,
			sector.NameNl,
			sector.Municipality,
			sector.Area is { } area ? new ReferenceSectorAreaResponse(area.South, area.West, area.North, area.East) : null,
			[.. sector.Sources.Select(source => new OfficialDocumentResponse(source.Url, source.ETag, source.Length, source.LastModified, source.Sha256))],
			[.. sector.Streets.Select(ToResponse)],
			[.. sector.Tolerances.Select(ToResponse)]);
	}

	/// <summary>
	/// Maps a tolerance agreement.
	/// </summary>
	/// <param name="tolerance">The agreement.</param>
	/// <returns>The transport record.</returns>
	private static ReferenceToleranceResponse ToResponse(ToleranceAgreement tolerance)
	{
		return new ReferenceToleranceResponse(tolerance.Code, tolerance.Label, tolerance.Commune, [.. tolerance.Streets.Select(ToResponse)]);
	}

	/// <summary>
	/// Maps a street row.
	/// </summary>
	/// <param name="street">The street row.</param>
	/// <returns>The transport record.</returns>
	private static ReferenceStreetResponse ToResponse(SectorStreet street)
	{
		return new ReferenceStreetResponse(street.FrenchName, street.DutchName, street.Odd, street.Even, street.Postcode);
	}
	#endregion
}
