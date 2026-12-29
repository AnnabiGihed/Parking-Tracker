using System.Text.Json;
using System.Globalization;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Tolerances;
using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Seeding;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads the five reference data seed files embedded in this assembly (ADR-0043, the one place R13 allows data files:
///              seeding) into domain records. The files are the first version of the municipalities, the City sectors, the
///              tolerance sectors, the curated vehicle makes (ADR-0042) and the rules of the low-emission zone. The seeder publishes the municipalities and the sectors once; the vehicle makes and
///              the low-emission zone rules are published again at every start of the jobs host. The files hold the shape the phone reads,
///              so a street row is four texts (French name, Dutch name, odd side, even side) and a postcode when there is one. A
///              file that is missing or malformed is a defect of the build, not a runtime condition, so it throws.
/// </summary>
public static class ReferenceSeedReader
{
	#region Constants
	/// <summary>
	/// The file name of the municipalities.
	/// </summary>
	private const string MunicipalitiesFile = "municipalities.json";

	/// <summary>
	/// The file name of the City of Brussels sectors.
	/// </summary>
	private const string CitySectorsFile = "city-sectors.json";

	/// <summary>
	/// The file name of the sectors that carry tolerance agreements.
	/// </summary>
	private const string ToleranceSectorsFile = "tolerance-sectors.json";

	/// <summary>
	/// The file name of the curated vehicle makes.
	/// </summary>
	private const string VehicleMakesFile = "vehicle-makes.json";

	/// <summary>
	/// The file name of the rules of the low-emission zone.
	/// </summary>
	private const string LowEmissionZoneRulesFile = "lez-rules.json";

	/// <summary>
	/// The number of cells of a street row without a postcode.
	/// </summary>
	private const int CellsWithoutPostcode = 4;

	/// <summary>
	/// The number of cells of a street row with a postcode.
	/// </summary>
	private const int CellsWithPostcode = 5;

	/// <summary>
	/// The number of bounds of a sector area: south, west, north, east.
	/// </summary>
	private const int AreaBounds = 4;
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the municipalities seed file, in file order.
	/// </summary>
	/// <returns>The municipalities.</returns>
	/// <exception cref="InvalidDataException">The file is missing or malformed.</exception>
	public static IReadOnlyList<Municipality> ReadMunicipalities()
	{
		return Read(MunicipalitiesFile, root => root.EnumerateArray().Select(ToMunicipality).ToList());
	}

	/// <summary>
	/// Reads the City of Brussels sectors seed file, in file order.
	/// </summary>
	/// <returns>The sectors.</returns>
	/// <exception cref="InvalidDataException">The file is missing or malformed.</exception>
	public static IReadOnlyList<SectorDefinition> ReadCitySectors()
	{
		return Read(CitySectorsFile, ToSectors);
	}

	/// <summary>
	/// Reads the tolerance sectors seed file, in file order.
	/// </summary>
	/// <returns>The sectors.</returns>
	/// <exception cref="InvalidDataException">The file is missing or malformed.</exception>
	public static IReadOnlyList<SectorDefinition> ReadToleranceSectors()
	{
		return Read(ToleranceSectorsFile, ToSectors);
	}

	/// <summary>
	/// Reads the curated vehicle makes seed file, in file order, which is the order the screens show them. The file keeps the shape
	/// it had as an embedded data file of the upstream project: an object with a <c>makes</c> array of code, name and aliases. A
	/// code listed twice or a spelling that leads to two makes makes the file invalid, as it does for the vehicle catalogue.
	/// </summary>
	/// <returns>The makes with their aliases.</returns>
	/// <exception cref="InvalidDataException">The file is missing or malformed.</exception>
	public static IReadOnlyList<VehicleMakeEntry> ReadVehicleMakes()
	{
		return Read(VehicleMakesFile, ToVehicleMakes);
	}

	/// <summary>
	/// Reads the rules of the Brussels low-emission zone, in file order. Each row carries the day the file was read from the official
	/// site. A fuel group and step listed twice, or a last day on a step that is not allowed, makes the file invalid.
	/// </summary>
	/// <returns>The rows.</returns>
	/// <exception cref="InvalidDataException">The file is missing or malformed.</exception>
	public static IReadOnlyList<LowEmissionRuleEntry> ReadLowEmissionZoneRules()
	{
		return Read(LowEmissionZoneRulesFile, ToLowEmissionZoneRules);
	}
	#endregion

	#region Internal Methods
	/// <summary>
	/// Converts the root object of the low-emission zone file.
	/// </summary>
	/// <param name="root">The root element.</param>
	/// <returns>The rows in file order.</returns>
	/// <exception cref="FormatException">There is no rule, a group and step is listed twice, or a value is unknown or contradicts another.</exception>
	internal static List<LowEmissionRuleEntry> ToLowEmissionZoneRules(JsonElement root)
	{
		var readOn = Day(Text(root, "readOn"));
		var rows = root.GetProperty("rules").EnumerateArray().Select(element => new LowEmissionRuleEntry(readOn, ToLowEmissionRule(element))).ToList();
		if (rows.Count == 0 || rows.DistinctBy(row => (row.Rule.FuelGroup, row.Rule.Step)).Count() != rows.Count)
		{
			throw new FormatException("The low-emission zone needs rules, one per fuel group and step.");
		}

		return rows;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Parses an embedded file and converts its root.
	/// </summary>
	/// <typeparam name="T">The type of the converted value.</typeparam>
	/// <param name="fileName">The file name.</param>
	/// <param name="convert">Converts the root element.</param>
	/// <returns>The converted content.</returns>
	/// <exception cref="InvalidDataException">The file is missing or malformed.</exception>
	private static List<T> Read<T>(string fileName, Func<JsonElement, List<T>> convert)
	{
		using var stream = SeedFile.OpenRead(fileName);
		try
		{
			using var document = JsonDocument.Parse(stream);
			return convert(document.RootElement);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException)
		{
			throw new InvalidDataException($"The seed file '{fileName}' is invalid: {exception.Message}", exception);
		}
	}

	/// <summary>
	/// Converts the root object of a sectors file; its keys repeat the sector identifiers and are not read.
	/// </summary>
	/// <param name="root">The root element.</param>
	/// <returns>The sectors in file order.</returns>
	private static List<SectorDefinition> ToSectors(JsonElement root)
	{
		return [.. root.EnumerateObject().Select(property => ToSector(property.Value))];
	}

	/// <summary>
	/// Converts the root object of the vehicle makes file and checks that the spellings of its makes do not collide.
	/// </summary>
	/// <param name="root">The root element.</param>
	/// <returns>The makes in file order.</returns>
	/// <exception cref="FormatException">A code or a name is empty, or a code or a spelling is listed for two makes.</exception>
	private static List<VehicleMakeEntry> ToVehicleMakes(JsonElement root)
	{
		var makes = root.GetProperty("makes").EnumerateArray().Select(ToVehicleMake).ToList();
		var resolver = VehicleMakeResolver.Create(makes);
		return resolver.IsSuccess ? makes : throw new FormatException(resolver.Error.Message);
	}

	/// <summary>
	/// Converts a rule element of the low-emission zone.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <returns>The rule.</returns>
	/// <exception cref="FormatException">A value is unknown, or a step that is not allowed has a last day.</exception>
	private static LowEmissionRule ToLowEmissionRule(JsonElement element)
	{
		var allowed = element.GetProperty("allowed").GetBoolean();
		var text = OptionalText(element, "lastAllowedDay");
		if (!allowed && text is not null)
		{
			throw new FormatException("A step that is not allowed has no last day.");
		}

		return new LowEmissionRule(Named<LowEmissionFuelGroup>(element, "fuelGroup"), Named<LowEmissionStep>(element, "step"), allowed, text is null ? null : Day(text));
	}

	/// <summary>
	/// Reads a property that names a value of an enumeration.
	/// </summary>
	/// <typeparam name="T">The enumeration.</typeparam>
	/// <param name="element">The JSON object.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The value.</returns>
	/// <exception cref="FormatException">The text is not the name of a value.</exception>
	private static T Named<T>(JsonElement element, string name)
		where T : struct, Enum
	{
		var text = Text(element, name);
		return text.Length > 0 && char.IsLetter(text[0]) && Enum.TryParse<T>(text, ignoreCase: false, out var value) && Enum.IsDefined(value)
			? value
			: throw new FormatException($"Unknown {name} '{text}'.");
	}

	/// <summary>
	/// Reads a day written as <c>yyyy-MM-dd</c>.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The day.</returns>
	/// <exception cref="FormatException">The text is not a day.</exception>
	private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

	/// <summary>
	/// Converts a vehicle make element.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <returns>The make.</returns>
	private static VehicleMakeEntry ToVehicleMake(JsonElement element)
	{
		var code = Text(element, "code");
		var name = Text(element, "name");
		return code.Length == 0 || name.Length == 0
			? throw new FormatException("A vehicle make needs a code and a name.")
			: new VehicleMakeEntry(code, name, Texts(element, "aliases"));
	}

	/// <summary>
	/// Converts a municipality element.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <returns>The municipality.</returns>
	private static Municipality ToMunicipality(JsonElement element)
	{
		var kind = Text(element, "kind");
		if (kind.Length == 0 || !char.IsLetter(kind[0]) || !Enum.TryParse<MunicipalityKind>(kind, ignoreCase: true, out var parsedKind) || !Enum.IsDefined(parsedKind))
		{
			throw new FormatException($"Unknown municipality kind '{kind}'.");
		}

		return new Municipality(
			Text(element, "id"),
			Text(element, "name"),
			Text(element, "nameNl"),
			Text(element, "mu"),
			parsedKind,
			Texts(element, "prefixes"),
			Texts(element, "lim"),
			OptionalText(element, "noteKey"));
	}

	/// <summary>
	/// Converts a sector element. The sector-level <c>kind</c> property of the City sectors carries no information and is not read.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <returns>The sector.</returns>
	private static SectorDefinition ToSector(JsonElement element)
	{
		return new SectorDefinition(
			Text(element, "id"),
			Text(element, "name"),
			Text(element, "nameNl"),
			OptionalText(element, "municipality"),
			ToArea(element),
			Items(element, "sources", ToFingerprint),
			Items(element, "streets", row => ToStreet(row, emptyMeansWholeSide: true)),
			Items(element, "tolerances", ToTolerance));
	}

	/// <summary>
	/// Converts the area of a sector element.
	/// </summary>
	/// <param name="sector">The JSON object of the sector.</param>
	/// <returns>The area, or <see langword="null"/> when the sector has none.</returns>
	private static SectorArea? ToArea(JsonElement sector)
	{
		if (!sector.TryGetProperty("area", out var area))
		{
			return null;
		}

		var bounds = area.EnumerateArray().Select(value => value.GetDouble()).ToArray();
		return bounds.Length == AreaBounds
			? new SectorArea(bounds[0], bounds[1], bounds[2], bounds[3])
			: throw new FormatException("A sector area needs four bounds: south, west, north, east.");
	}

	/// <summary>
	/// Converts a source element into the fingerprint of an official document.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <returns>The fingerprint.</returns>
	private static SourceFingerprint ToFingerprint(JsonElement element)
	{
		return new SourceFingerprint(
			Text(element, "url"),
			OptionalText(element, "etag"),
			element.GetProperty("length").GetInt64(),
			OptionalText(element, "lastModified"),
			Text(element, "sha256"));
	}

	/// <summary>
	/// Converts a tolerance agreement element; its street rows read an empty side cell as not covered.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <returns>The agreement.</returns>
	private static ToleranceAgreement ToTolerance(JsonElement element)
	{
		return new ToleranceAgreement(
			Text(element, "code"),
			Text(element, "label"),
			Text(element, "commune"),
			Items(element, "streets", row => ToStreet(row, emptyMeansWholeSide: false)));
	}

	/// <summary>
	/// Converts a street row element.
	/// </summary>
	/// <param name="row">The JSON array of one street row.</param>
	/// <param name="emptyMeansWholeSide">What an empty side cell means for the row.</param>
	/// <returns>The street row.</returns>
	private static SectorStreet ToStreet(JsonElement row, bool emptyMeansWholeSide)
	{
		var cells = row.EnumerateArray().Select(cell => cell.GetString() ?? throw new FormatException("A street cell is null.")).ToArray();
		if (cells.Length is not (CellsWithoutPostcode or CellsWithPostcode))
		{
			throw new FormatException($"A street row has {cells.Length} cells; expected {CellsWithoutPostcode} or {CellsWithPostcode}.");
		}

		return new SectorStreet(cells[0], cells[1], cells[2], cells[3], cells.Length == CellsWithPostcode ? cells[4] : null, emptyMeansWholeSide);
	}

	/// <summary>
	/// Reads a required text property.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The text.</returns>
	private static string Text(JsonElement element, string name)
	{
		return element.GetProperty(name).GetString() ?? throw new FormatException($"Property '{name}' is null.");
	}

	/// <summary>
	/// Reads an optional text property.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The text, or <see langword="null"/> when the property is absent or null.</returns>
	private static string? OptionalText(JsonElement element, string name)
	{
		return element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() : null;
	}

	/// <summary>
	/// Reads an array of texts.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The texts, empty when the property is absent.</returns>
	private static List<string> Texts(JsonElement element, string name)
	{
		return element.TryGetProperty(name, out var values)
			? [.. values.EnumerateArray().Select(value => value.GetString() ?? throw new FormatException($"An item of '{name}' is null."))]
			: [];
	}

	/// <summary>
	/// Reads an array and converts each element.
	/// </summary>
	/// <typeparam name="T">The type of the converted value.</typeparam>
	/// <param name="element">The JSON object.</param>
	/// <param name="name">The property name.</param>
	/// <param name="convert">Converts each element.</param>
	/// <returns>The converted elements, empty when the property is absent.</returns>
	private static List<T> Items<T>(JsonElement element, string name, Func<JsonElement, T> convert)
	{
		return element.TryGetProperty(name, out var values) ? [.. values.EnumerateArray().Select(convert)] : [];
	}
	#endregion
}
