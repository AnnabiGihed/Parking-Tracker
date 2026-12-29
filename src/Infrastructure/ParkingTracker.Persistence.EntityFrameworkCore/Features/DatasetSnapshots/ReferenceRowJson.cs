using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Tolerances;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.LowEmissionZones;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Municipalities;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Sectors;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.VehicleMakes;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.VehicleModels;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the reference data records into the column values of their row tables and back (ADR-0043). The nested lists of a
///              row are written as compact JSON in a fixed property order, so the same records always give the same text and the
///              same content hash. A street is an array of four texts (French name, Dutch name, odd side, even side) with the
///              postcode as a fifth when there is one, the shape of the seed files. The flag that says what an empty side cell means
///              is not stored: it belongs to the table that holds the street (a sector's own streets read an empty cell as the
///              whole side, those of a tolerance agreement as not covered), exactly as the phone reads the files.
/// </summary>
internal static class ReferenceRowJson
{
	#region Constants
	/// <summary>
	/// The number of cells of a street row that carries a postcode.
	/// </summary>
	private const int PostcodeCells = 5;
	#endregion

	#region Static Instances
	/// <summary>
	/// Writes compact JSON that keeps accented letters as they are.
	/// </summary>
	private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
	#endregion

	#region Internal Methods
	/// <summary>
	/// Writes a list of texts as a JSON array.
	/// </summary>
	/// <param name="texts">The texts.</param>
	/// <returns>The JSON text.</returns>
	internal static string WriteTexts(IReadOnlyList<string> texts)
	{
		return Write(writer => WriteTexts(writer, texts));
	}

	/// <summary>
	/// Reads a JSON array of texts.
	/// </summary>
	/// <param name="json">The JSON text.</param>
	/// <returns>The texts.</returns>
	internal static List<string> ReadTexts(string json)
	{
		using var document = JsonDocument.Parse(json);
		return [.. document.RootElement.EnumerateArray().Select(item => item.GetString() ?? throw new JsonException("A text of the list is null."))];
	}

	/// <summary>
	/// Writes the document fingerprints of a sector as a JSON array of objects.
	/// </summary>
	/// <param name="sources">The fingerprints.</param>
	/// <returns>The JSON text.</returns>
	internal static string WriteSources(IReadOnlyList<SourceFingerprint> sources)
	{
		return Write(writer =>
		{
			writer.WriteStartArray();
			foreach (var source in sources)
			{
				writer.WriteStartObject();
				writer.WriteString("url", source.Url);
				writer.WriteString("etag", source.ETag);
				writer.WriteNumber("length", source.Length);
				writer.WriteString("lastModified", source.LastModified);
				writer.WriteString("sha256", source.Sha256);
				writer.WriteEndObject();
			}

			writer.WriteEndArray();
		});
	}

	/// <summary>
	/// Reads the document fingerprints of a sector.
	/// </summary>
	/// <param name="json">The JSON text.</param>
	/// <returns>The fingerprints.</returns>
	internal static List<SourceFingerprint> ReadSources(string json)
	{
		using var document = JsonDocument.Parse(json);
		return [.. document.RootElement.EnumerateArray().Select(ToFingerprint)];
	}

	/// <summary>
	/// Writes street rows as a JSON array of arrays of four or five texts.
	/// </summary>
	/// <param name="streets">The street rows.</param>
	/// <returns>The JSON text.</returns>
	internal static string WriteStreets(IReadOnlyList<SectorStreet> streets)
	{
		return Write(writer => WriteStreets(writer, streets));
	}

	/// <summary>
	/// Reads street rows.
	/// </summary>
	/// <param name="json">The JSON text.</param>
	/// <param name="emptyMeansWholeSide">What an empty side cell means for these rows.</param>
	/// <returns>The street rows.</returns>
	internal static List<SectorStreet> ReadStreets(string json, bool emptyMeansWholeSide)
	{
		using var document = JsonDocument.Parse(json);
		return ToStreets(document.RootElement, emptyMeansWholeSide);
	}

	/// <summary>
	/// Writes tolerance agreements as a JSON array of objects, each with its street rows.
	/// </summary>
	/// <param name="tolerances">The agreements.</param>
	/// <returns>The JSON text.</returns>
	internal static string WriteTolerances(IReadOnlyList<ToleranceAgreement> tolerances)
	{
		return Write(writer =>
		{
			writer.WriteStartArray();
			foreach (var tolerance in tolerances)
			{
				writer.WriteStartObject();
				writer.WriteString("code", tolerance.Code);
				writer.WriteString("label", tolerance.Label);
				writer.WriteString("commune", tolerance.Commune);
				writer.WritePropertyName("streets");
				WriteStreets(writer, tolerance.Streets);
				writer.WriteEndObject();
			}

			writer.WriteEndArray();
		});
	}

	/// <summary>
	/// Reads tolerance agreements; their street rows read an empty side cell as not covered.
	/// </summary>
	/// <param name="json">The JSON text.</param>
	/// <returns>The agreements.</returns>
	internal static List<ToleranceAgreement> ReadTolerances(string json)
	{
		using var document = JsonDocument.Parse(json);
		return [.. document.RootElement.EnumerateArray().Select(ToTolerance)];
	}

	/// <summary>
	/// Turns a municipality into its row values.
	/// </summary>
	/// <param name="municipality">The municipality.</param>
	/// <returns>The column values, in the order of the columns of <c>reference_municipalities</c>.</returns>
	internal static object?[] ToValues(Municipality municipality)
	{
		return
		[
			municipality.Id,
			municipality.Name,
			municipality.NameNl,
			municipality.Mu,
			municipality.Kind.ToString(),
			WriteTexts(municipality.Prefixes),
			WriteTexts(municipality.Lims),
			municipality.NoteKey,
		];
	}

	/// <summary>
	/// Turns a vehicle make into its row values.
	/// </summary>
	/// <param name="make">The make.</param>
	/// <returns>The column values, in the order of the columns of <c>reference_vehicle_makes</c>.</returns>
	internal static object?[] ToValues(VehicleMakeEntry make)
	{
		return [make.Code, make.Name, WriteTexts(make.Aliases)];
	}

	/// <summary>
	/// Turns a rule of the low-emission zone into its row values.
	/// </summary>
	/// <param name="entry">The rule and the day it was read.</param>
	/// <returns>The column values, in the order of the columns of <c>reference_lez_rules</c>.</returns>
	internal static object?[] ToValues(LowEmissionRuleEntry entry)
	{
		return [entry.Rule.FuelGroup.ToString(), entry.Rule.Step.ToString(), entry.Rule.Allowed, entry.Rule.LastAllowedDay, entry.ReadOn];
	}

	/// <summary>
	/// Turns a vehicle model into its row values.
	/// </summary>
	/// <param name="model">The model.</param>
	/// <returns>The column values, in the order of the columns of <c>reference_vehicle_models</c>.</returns>
	internal static object?[] ToValues(VehicleModelEntry model)
	{
		return [model.MakeCode, model.Name, model.FirstYear, model.LastYear, model.Registrations];
	}

	/// <summary>
	/// Turns a sector into its row values.
	/// </summary>
	/// <param name="sector">The sector.</param>
	/// <returns>The column values, in the order of the columns of a sector table.</returns>
	internal static object?[] ToValues(SectorDefinition sector)
	{
		var area = sector.Area;
		return
		[
			sector.Id,
			sector.Name,
			sector.NameNl,
			sector.Municipality,
			area is null ? null : (decimal)area.South,
			area is null ? null : (decimal)area.West,
			area is null ? null : (decimal)area.North,
			area is null ? null : (decimal)area.East,
			WriteSources(sector.Sources),
			WriteStreets(sector.Streets),
			WriteTolerances(sector.Tolerances),
		];
	}

	/// <summary>
	/// Turns a municipality row back into the municipality.
	/// </summary>
	/// <param name="row">The row.</param>
	/// <returns>The municipality.</returns>
	internal static Municipality ToMunicipality(MunicipalityRow row)
	{
		return new Municipality(
			row.MunicipalityId,
			row.Name,
			row.NameNl,
			row.Mu,
			Enum.Parse<MunicipalityKind>(row.Kind),
			ReadTexts(row.Prefixes),
			ReadTexts(row.Lims),
			row.NoteKey);
	}

	/// <summary>
	/// Turns a vehicle make row back into the make.
	/// </summary>
	/// <param name="row">The row.</param>
	/// <returns>The make.</returns>
	internal static VehicleMakeEntry ToVehicleMake(VehicleMakeRow row)
	{
		return new VehicleMakeEntry(row.MakeCode, row.Name, ReadTexts(row.Aliases));
	}

	/// <summary>
	/// Turns a low-emission zone row back into the rule.
	/// </summary>
	/// <param name="row">The row.</param>
	/// <returns>The rule and the day it was read.</returns>
	internal static LowEmissionRuleEntry ToLowEmissionRule(LowEmissionRuleRow row)
	{
		return new LowEmissionRuleEntry(
			row.RulesReadOn,
			new LowEmissionRule(Enum.Parse<LowEmissionFuelGroup>(row.FuelGroup), Enum.Parse<LowEmissionStep>(row.Step), row.Allowed, row.LastAllowedDay));
	}

	/// <summary>
	/// Turns a vehicle model row back into the model.
	/// </summary>
	/// <param name="row">The row.</param>
	/// <returns>The model.</returns>
	internal static VehicleModelEntry ToVehicleModel(VehicleModelRow row)
	{
		return new VehicleModelEntry(row.MakeCode, row.Name, row.FirstYear, row.LastYear, row.Registrations);
	}

	/// <summary>
	/// Turns a sector row back into the sector.
	/// </summary>
	/// <param name="row">The row.</param>
	/// <returns>The sector.</returns>
	internal static SectorDefinition ToSector(SectorRow row)
	{
		var area = row.South is { } south && row.West is { } west && row.North is { } north && row.East is { } east
			? new SectorArea((double)south, (double)west, (double)north, (double)east)
			: null;
		return new SectorDefinition(
			row.SectorId,
			row.Name,
			row.NameNl,
			row.Municipality,
			area,
			ReadSources(row.Sources),
			ReadStreets(row.Streets, emptyMeansWholeSide: true),
			ReadTolerances(row.Tolerances));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes a JSON document with the shared options.
	/// </summary>
	/// <param name="write">Writes the content.</param>
	/// <returns>The JSON text.</returns>
	private static string Write(Action<Utf8JsonWriter> write)
	{
		using var stream = new MemoryStream();
		using (var writer = new Utf8JsonWriter(stream, WriterOptions))
		{
			write(writer);
		}

		return Encoding.UTF8.GetString(stream.ToArray());
	}

	/// <summary>
	/// Writes a list of texts into a writer.
	/// </summary>
	/// <param name="writer">The writer.</param>
	/// <param name="texts">The texts.</param>
	private static void WriteTexts(Utf8JsonWriter writer, IReadOnlyList<string> texts)
	{
		writer.WriteStartArray();
		foreach (var text in texts)
		{
			writer.WriteStringValue(text);
		}

		writer.WriteEndArray();
	}

	/// <summary>
	/// Writes street rows into a writer.
	/// </summary>
	/// <param name="writer">The writer.</param>
	/// <param name="streets">The street rows.</param>
	private static void WriteStreets(Utf8JsonWriter writer, IReadOnlyList<SectorStreet> streets)
	{
		writer.WriteStartArray();
		foreach (var street in streets)
		{
			writer.WriteStartArray();
			writer.WriteStringValue(street.FrenchName);
			writer.WriteStringValue(street.DutchName);
			writer.WriteStringValue(street.Odd);
			writer.WriteStringValue(street.Even);
			if (street.Postcode is not null)
			{
				writer.WriteStringValue(street.Postcode);
			}

			writer.WriteEndArray();
		}

		writer.WriteEndArray();
	}

	/// <summary>
	/// Converts a JSON array of street arrays.
	/// </summary>
	/// <param name="array">The JSON array.</param>
	/// <param name="emptyMeansWholeSide">What an empty side cell means for these rows.</param>
	/// <returns>The street rows.</returns>
	private static List<SectorStreet> ToStreets(JsonElement array, bool emptyMeansWholeSide)
	{
		return [.. array.EnumerateArray().Select(row => ToStreet(row, emptyMeansWholeSide))];
	}

	/// <summary>
	/// Converts a JSON array of four or five texts into a street row.
	/// </summary>
	/// <param name="row">The JSON array.</param>
	/// <param name="emptyMeansWholeSide">What an empty side cell means for the row.</param>
	/// <returns>The street row.</returns>
	private static SectorStreet ToStreet(JsonElement row, bool emptyMeansWholeSide)
	{
		var cells = row.EnumerateArray().Select(cell => cell.GetString() ?? throw new JsonException("A street cell is null.")).ToArray();
		return new SectorStreet(cells[0], cells[1], cells[2], cells[3], cells.Length == PostcodeCells ? cells[4] : null, emptyMeansWholeSide);
	}

	/// <summary>
	/// Converts a tolerance agreement object; its street rows read an empty side cell as not covered.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <returns>The agreement.</returns>
	private static ToleranceAgreement ToTolerance(JsonElement element)
	{
		return new ToleranceAgreement(
			Text(element, "code"),
			Text(element, "label"),
			Text(element, "commune"),
			ToStreets(element.GetProperty("streets"), emptyMeansWholeSide: false));
	}

	/// <summary>
	/// Converts a fingerprint object.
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
	/// Reads a required text property.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The text.</returns>
	private static string Text(JsonElement element, string name)
	{
		return element.GetProperty(name).GetString() ?? throw new JsonException($"Property '{name}' is null.");
	}

	/// <summary>
	/// Reads an optional text property.
	/// </summary>
	/// <param name="element">The JSON object.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The text, or <see langword="null"/>.</returns>
	private static string? OptionalText(JsonElement element, string name)
	{
		return element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() : null;
	}
	#endregion
}
