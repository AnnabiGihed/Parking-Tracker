using ParkingTracker.Contracts.Features.ReferenceData;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Tolerances;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.Infrastructure.Features.Sectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the answer of the reference data route into the domain records of the decision. The rows of a sector's streets read an
///              empty cell as the whole side; the rows of a tolerance agreement read it as not covered (<see cref="SectorStreet.EmptyMeansWholeSide"/>),
///              exactly as the phone read the shipped files before ADR-0043.
/// </summary>
internal static class ReferenceDataMapper
{
	#region Public Methods
	/// <summary>
	/// Converts the answer.
	/// </summary>
	/// <param name="response">The answer of the API.</param>
	/// <returns>The data set.</returns>
	/// <exception cref="FormatException">A municipality names a kind that does not exist.</exception>
	public static ReferenceDataSet ToDataSet(ReferenceDataResponse response)
	{
		ArgumentNullException.ThrowIfNull(response);
		return new ReferenceDataSet(
			[.. response.Municipalities.Select(ToMunicipality)],
			[.. response.CitySectors.Select(ToSector)],
			[.. response.ToleranceSectors.Select(ToSector)],
			[.. (response.VehicleMakes ?? []).Select(make => new VehicleMakeEntry(make.Code, make.Name, []))],
			response.LowEmissionZone is { } zone ? ToRules(zone) : null);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Converts the rules of the low-emission zone. A row with a fuel group or step this version does not know is left out, so the
	/// check answers that it cannot tell for the vehicles it was about.
	/// </summary>
	/// <param name="zone">The rules of the answer.</param>
	/// <returns>The rules.</returns>
	private static LowEmissionRules ToRules(ReferenceLowEmissionZoneResponse zone)
	{
		var rules = new List<LowEmissionRule>();
		foreach (var row in zone.Rules ?? [])
		{
			if (TryName<LowEmissionFuelGroup>(row.FuelGroup, out var group) && TryName<LowEmissionStep>(row.Step, out var step))
			{
				rules.Add(new LowEmissionRule(group, step, row.Allowed, row.LastAllowedDay));
			}
		}

		return new LowEmissionRules(zone.RulesReadOn, rules);
	}

	/// <summary>
	/// Reads a name of an enumeration value; a number is not a name.
	/// </summary>
	/// <typeparam name="T">The enumeration.</typeparam>
	/// <param name="text">The text.</param>
	/// <param name="value">The value when the text names one.</param>
	/// <returns><see langword="true"/> when the text names a value.</returns>
	private static bool TryName<T>(string? text, out T value)
		where T : struct, Enum
	{
		value = default;
		return text is { Length: > 0 } && char.IsLetter(text[0]) && Enum.TryParse(text, ignoreCase: false, out value) && Enum.IsDefined(value);
	}

	/// <summary>
	/// Converts a municipality.
	/// </summary>
	/// <param name="municipality">The municipality of the answer.</param>
	/// <returns>The domain municipality.</returns>
	private static Municipality ToMunicipality(ReferenceMunicipalityResponse municipality)
	{
		if (municipality.Kind is not { Length: > 0 } kind || !char.IsLetter(kind[0]) || !Enum.TryParse<MunicipalityKind>(kind, ignoreCase: false, out var parsed) || !Enum.IsDefined(parsed))
		{
			throw new FormatException("A municipality names an unknown kind.");
		}

		return new Municipality(municipality.Id, municipality.Name, municipality.NameNl, municipality.Mu, parsed, [.. municipality.Prefixes], [.. municipality.Lims], municipality.NoteKey);
	}

	/// <summary>
	/// Converts a sector.
	/// </summary>
	/// <param name="sector">The sector of the answer.</param>
	/// <returns>The domain sector.</returns>
	private static SectorDefinition ToSector(ReferenceSectorResponse sector)
	{
		return new SectorDefinition(
			sector.Id,
			sector.Name,
			sector.NameNl,
			sector.Municipality,
			sector.Area is { } area ? new SectorArea(area.South, area.West, area.North, area.East) : null,
			[.. sector.Sources.Select(source => new SourceFingerprint(source.Url, source.ETag, source.Length, source.LastModified, source.Sha256))],
			[.. sector.Streets.Select(street => ToStreet(street, emptyMeansWholeSide: true))],
			[.. sector.Tolerances.Select(ToTolerance)]);
	}

	/// <summary>
	/// Converts a tolerance agreement.
	/// </summary>
	/// <param name="tolerance">The agreement of the answer.</param>
	/// <returns>The domain agreement.</returns>
	private static ToleranceAgreement ToTolerance(ReferenceToleranceResponse tolerance)
	{
		return new ToleranceAgreement(tolerance.Code, tolerance.Label, tolerance.Commune, [.. tolerance.Streets.Select(street => ToStreet(street, emptyMeansWholeSide: false))]);
	}

	/// <summary>
	/// Converts a street row.
	/// </summary>
	/// <param name="street">The row of the answer.</param>
	/// <param name="emptyMeansWholeSide">Whether an empty cell stands for the whole side.</param>
	/// <returns>The domain row.</returns>
	private static SectorStreet ToStreet(ReferenceStreetResponse street, bool emptyMeansWholeSide)
	{
		return new SectorStreet(street.FrenchName, street.DutchName, street.Odd, street.Even, street.Postcode, emptyMeansWholeSide);
	}
	#endregion
}
