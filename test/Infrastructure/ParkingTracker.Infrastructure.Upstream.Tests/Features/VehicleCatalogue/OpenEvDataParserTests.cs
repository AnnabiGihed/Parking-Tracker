using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Charging;
using ParkingTracker.Infrastructure.Upstream.Features.VehicleCatalogue;

namespace ParkingTracker.Infrastructure.Upstream.Tests.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="OpenEvDataParser"/> on a trimmed recording of the pinned Open EV Data file (six entries: a
///              motorbike, a Tesla Supercharger port, a Tesla CCS port and cars with and without a range) and on small documents
///              for the malformed entries. The whole pinned file (1,282 cars) is not committed: it is 1.5 MB.
/// </summary>
public sealed class OpenEvDataParserTests
{
	#region Constants
	/// <summary>
	/// The recording of six entries of the pinned file, which the build copies next to the tests.
	/// </summary>
	private const string SampleFixture = "Fixtures/OpenEvData/ev-data.sample.json";

	/// <summary>
	/// A well-formed car entry of a document, to which a test adds or removes one value.
	/// </summary>
	private const string ValidEntry = "{\"id\":\"a7805129-057a-45a1-b9a5-3cef58aceb3d\",\"brand\":\"Abarth\",\"model\":\"500E\",\"vehicle_type\":\"car\",\"release_year\":2024,\"usable_battery_size\":42.2}";
	#endregion

	#region Fixture Tests
	/// <summary>
	/// Verifies that only the cars of the recording are kept, in file order, and that the motorbike is counted.
	/// </summary>
	[Fact]
	public void Parse_Sample_ShouldKeepTheCarsAndCountTheMotorbike()
	{
		var result = ParseSample();

		result.Rows.Select(row => row.Model).Should().Equal("500E", "Model S", "Model 3", "e-tron GT quattro", "B-Klasse");
		result.NonCarEntries.Should().Be(1);
		result.DuplicateEntries.Should().Be(0);
		result.MalformedEntries.Should().Be(0);
	}

	/// <summary>
	/// Verifies the identity, the make, the battery and the charging of a car with a single CCS port and no range.
	/// </summary>
	[Fact]
	public void Parse_AbarthWithoutRange_ShouldReadTheChargingAndLeaveTheRangeEmpty()
	{
		var row = ParseSample().Rows[0];

		row.OevId.Should().Be(Guid.Parse("a7805129-057a-45a1-b9a5-3cef58aceb3d"));
		row.Brand.Should().Be("Abarth");
		row.MakeCode.Should().Be("abarth");
		row.Variant.Should().Be("hatchback");
		row.ReleaseYear.Should().Be(2024);
		row.UsableBatteryKwh.Should().Be(42.2);
		row.AcConnectors.Should().Equal(ChargingConnector.Type2);
		row.AcMaxKw.Should().Be(11);
		row.DcConnectors.Should().Equal(ChargingConnector.Ccs);
		row.DcMaxKw.Should().Be(85);
		row.ConsumptionKwhPer100Km.Should().Be(22.2);
		row.RangeKm.Should().BeNull();
	}

	/// <summary>
	/// Verifies that the Tesla Supercharger port is dropped from the plugs but kept in the raw ports.
	/// </summary>
	[Fact]
	public void Parse_TeslaSupercharger_ShouldDropTheConnectorAndKeepTheRawPort()
	{
		var row = ParseSample().Rows[1];

		row.DcConnectors.Should().Equal(ChargingConnector.Ccs, ChargingConnector.Chademo);
		row.DcPorts.Should().Equal("ccs", "chademo", "tesla_suc");
	}

	/// <summary>
	/// Verifies that the Tesla CCS port maps to CCS, once, and is kept raw.
	/// </summary>
	[Fact]
	public void Parse_TeslaCcs_ShouldMapToCcsOnce()
	{
		var row = ParseSample().Rows[2];

		row.DcConnectors.Should().Equal(ChargingConnector.Ccs);
		row.DcPorts.Should().Equal("ccs", "tesla_ccs");
	}

	/// <summary>
	/// Verifies that a range is read when the file has one, and that the brand spellings resolve through the curated makes.
	/// </summary>
	[Fact]
	public void Parse_RangeAndBrands_ShouldReadTheRangeAndResolveTheMakes()
	{
		var rows = ParseSample().Rows;

		rows[3].RangeKm.Should().Be(420);
		rows.Select(row => row.MakeCode).Should().Equal("abarth", "tesla", "tesla", "audi", "mercedes-benz");
		rows[4].Brand.Should().Be("Mercedes");
	}
	#endregion

	#region Malformed Entry Tests
	/// <summary>
	/// Verifies that an entry without a required value, or with one of the wrong kind, is skipped and counted without an exception, while the good entry stays.
	/// </summary>
	/// <param name="entry">The malformed entry.</param>
	[Theory]
	[InlineData("{\"vehicle_type\":\"car\"}")]
	[InlineData("{\"id\":\"not-a-guid\",\"brand\":\"A\",\"model\":\"B\",\"vehicle_type\":\"car\",\"release_year\":2024,\"usable_battery_size\":42}")]
	[InlineData("{\"id\":\"a7805129-057a-45a1-b9a5-3cef58aceb3d\",\"brand\":\"\",\"model\":\"B\",\"vehicle_type\":\"car\",\"release_year\":2024,\"usable_battery_size\":42}")]
	[InlineData("{\"id\":\"a7805129-057a-45a1-b9a5-3cef58aceb3d\",\"brand\":\"A\",\"vehicle_type\":\"car\",\"release_year\":2024,\"usable_battery_size\":42}")]
	[InlineData("{\"id\":\"a7805129-057a-45a1-b9a5-3cef58aceb3d\",\"brand\":\"A\",\"model\":\"B\",\"vehicle_type\":\"car\",\"release_year\":\"soon\",\"usable_battery_size\":42}")]
	[InlineData("{\"id\":\"a7805129-057a-45a1-b9a5-3cef58aceb3d\",\"brand\":\"A\",\"model\":\"B\",\"vehicle_type\":\"car\",\"release_year\":2024}")]
	[InlineData("{\"id\":\"a7805129-057a-45a1-b9a5-3cef58aceb3d\",\"brand\":\"A\",\"model\":\"B\",\"vehicle_type\":\"car\",\"release_year\":2024,\"usable_battery_size\":0}")]
	[InlineData("{\"id\":\"a7805129-057a-45a1-b9a5-3cef58aceb3d\",\"brand\":\"A\",\"model\":\"B\",\"release_year\":2024,\"usable_battery_size\":42}")]
	[InlineData("42")]
	[InlineData("null")]
	public void Parse_MalformedEntry_ShouldBeSkippedAndCounted(string entry)
	{
		var result = Parse($"{{\"data\":[{entry},{ValidEntry}]}}");

		result.MalformedEntries.Should().Be(1);
		result.Rows.Should().ContainSingle().Which.Model.Should().Be("500E");
	}

	/// <summary>
	/// Verifies that optional values of the wrong kind read as unknown and do not skip the entry.
	/// </summary>
	[Fact]
	public void Parse_OptionalValuesOfTheWrongKind_ShouldReadAsUnknown()
	{
		const string entry = "{\"id\":\"a7805129-057a-45a1-b9a5-3cef58aceb3d\",\"brand\":\"Abarth\",\"model\":\"500E\",\"vehicle_type\":\"car\",\"release_year\":2024,\"usable_battery_size\":42.2,"
			+ "\"ac_charger\":{\"ports\":\"type2\",\"max_power\":\"fast\"},\"dc_charger\":null,\"energy_consumption\":{\"average_consumption\":null,\"range\":0}}";

		var row = Parse($"{{\"data\":[{entry}]}}").Rows.Should().ContainSingle().Subject;

		row.AcConnectors.Should().BeEmpty();
		row.AcMaxKw.Should().BeNull();
		row.DcConnectors.Should().BeEmpty();
		row.DcPorts.Should().BeEmpty();
		row.DcMaxKw.Should().BeNull();
		row.ConsumptionKwhPer100Km.Should().BeNull();
		row.RangeKm.Should().BeNull();
		row.Variant.Should().BeEmpty();
		row.MakeCode.Should().Be("abarth");
	}

	/// <summary>
	/// Verifies that an optional measurement that is not finite reads as unknown and keeps the car, as a number and as text.
	/// </summary>
	/// <param name="written">The measurement as the file writes it.</param>
	/// <param name="expected">The value read, or <see langword="null"/> when it is unknown.</param>
	[Theory]
	[InlineData("22", 22)]
	[InlineData("\"22\"", 22)]
	[InlineData("\"Infinity\"", null)]
	[InlineData("\"-Infinity\"", null)]
	[InlineData("\"NaN\"", null)]
	[InlineData("1e999", null)]
	[InlineData("\"1e999\"", null)]
	[InlineData("-1e999", null)]
	public void Parse_OptionalMeasurement_ShouldKeepTheCarAndReadOnlyFiniteValues(string written, int? expected)
	{
		var entry = ValidEntry[..^1]
			+ $",\"ac_charger\":{{\"max_power\":{written}}},\"dc_charger\":{{\"max_power\":{written}}},\"energy_consumption\":{{\"average_consumption\":{written},\"range\":{written}}}}}";

		var row = Parse($"{{\"data\":[{entry}]}}").Rows.Should().ContainSingle().Subject;

		row.AcMaxKw.Should().Be(expected);
		row.DcMaxKw.Should().Be(expected);
		row.ConsumptionKwhPer100Km.Should().Be(expected);
		row.RangeKm.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a fractional year, or a battery, power, consumption or range above the sane limit, makes the entry malformed.
	/// </summary>
	/// <param name="change">The text of the entry to replace.</param>
	/// <param name="replacement">The text to put in its place.</param>
	[Theory]
	[InlineData("\"release_year\":2024", "\"release_year\":2024.5")]
	[InlineData("\"usable_battery_size\":42.2", "\"usable_battery_size\":250.1")]
	[InlineData("}", ",\"ac_charger\":{\"max_power\":1000.5}}")]
	[InlineData("}", ",\"dc_charger\":{\"max_power\":5000}}")]
	[InlineData("}", ",\"energy_consumption\":{\"average_consumption\":1001}}")]
	[InlineData("}", ",\"energy_consumption\":{\"range\":1001}}")]
	public void Parse_ValueBeyondTheLimits_ShouldBeMalformed(string change, string replacement)
	{
		var entry = string.Equals(change, "}", StringComparison.Ordinal) ? ValidEntry[..^1] + replacement : ValidEntry.Replace(change, replacement, StringComparison.Ordinal);

		var result = Parse($"{{\"data\":[{entry}]}}");

		result.Rows.Should().BeEmpty();
		result.MalformedEntries.Should().Be(1);
	}

	/// <summary>
	/// Verifies that the values at the limits are accepted.
	/// </summary>
	[Fact]
	public void Parse_ValuesAtTheLimits_ShouldBeKept()
	{
		var entry = ValidEntry.Replace("42.2", "250", StringComparison.Ordinal)[..^1]
			+ ",\"ac_charger\":{\"max_power\":1000},\"dc_charger\":{\"max_power\":1000},\"energy_consumption\":{\"average_consumption\":1000,\"range\":1000}}";

		var row = Parse($"{{\"data\":[{entry}]}}").Rows.Should().ContainSingle().Subject;

		row.UsableBatteryKwh.Should().Be(250);
		row.RangeKm.Should().Be(1000);
	}

	/// <summary>
	/// Verifies that the vehicle type and the port names are compared without regard to case, and that the raw port names are kept as written.
	/// </summary>
	[Fact]
	public void Parse_UpperCaseTypeAndPorts_ShouldBeRead()
	{
		var entry = ValidEntry.Replace("\"car\"", "\"Car\"", StringComparison.Ordinal)[..^1]
			+ ",\"ac_charger\":{\"ports\":[\"TYPE2\"]},\"dc_charger\":{\"ports\":[\"CCS\",\"Tesla_SUC\"]}}";

		var row = Parse($"{{\"data\":[{entry}]}}").Rows.Should().ContainSingle().Subject;

		row.AcConnectors.Should().Equal(ChargingConnector.Type2);
		row.DcConnectors.Should().Equal(ChargingConnector.Ccs);
		row.DcPorts.Should().Equal("CCS", "Tesla_SUC");
	}

	/// <summary>
	/// Verifies that a motorbike type written in upper case is still not a car.
	/// </summary>
	[Fact]
	public void Parse_UpperCaseMotorbike_ShouldCountAsNonCar()
	{
		var result = Parse($"{{\"data\":[{ValidEntry.Replace("\"car\"", "\"MOTORBIKE\"", StringComparison.Ordinal)}]}}");

		result.NonCarEntries.Should().Be(1);
		result.Rows.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a second car with the same identifier is skipped and counted, and the first is kept.
	/// </summary>
	[Fact]
	public void Parse_DuplicateId_ShouldKeepTheFirstAndCountTheDuplicate()
	{
		var second = ValidEntry.Replace("500E", "Other", StringComparison.Ordinal);

		var result = Parse($"{{\"data\":[{ValidEntry},{second}]}}");

		result.Rows.Should().ContainSingle().Which.Model.Should().Be("500E");
		result.DuplicateEntries.Should().Be(1);
		result.MalformedEntries.Should().Be(0);
	}

	/// <summary>
	/// Verifies that a file that starts with a UTF-8 byte order mark is read.
	/// </summary>
	[Fact]
	public void Parse_ByteOrderMark_ShouldBeRead()
	{
		var result = Parse("\uFEFF{\"data\":[" + ValidEntry + "]}");

		result.Rows.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a car of a make that the curated makes do not list keeps its raw brand and has no make code.
	/// </summary>
	[Fact]
	public void Parse_UnlistedBrand_ShouldKeepTheBrandWithoutMakeCode()
	{
		var result = Parse($"{{\"data\":[{ValidEntry.Replace("Abarth", "Lightyear", StringComparison.Ordinal)}]}}");

		result.Rows[0].Brand.Should().Be("Lightyear");
		result.Rows[0].MakeCode.Should().BeNull();
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a file that is not the v1 layout is a bad-response failure, not an exception.
	/// </summary>
	/// <param name="json">The file content.</param>
	[Theory]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("{}")]
	[InlineData("{\"data\":{}}")]
	[InlineData("[]")]
	[InlineData(null)]
	[InlineData("   ")]
	public void Parse_UnexpectedFile_ShouldFail(string? json)
	{
		var result = OpenEvDataParser.Parse(json, Makes());

		result.Error.Code.Should().Be("OpenEvData.BadResponse");
		result.Error.Message.Should().Be("Open EV Data: unexpected answer");
	}

	/// <summary>
	/// Verifies that an empty data array is a success without rows.
	/// </summary>
	[Fact]
	public void Parse_EmptyData_ShouldGiveNoRows()
	{
		var result = Parse("{\"data\":[]}");

		result.Rows.Should().BeEmpty();
		result.MalformedEntries.Should().Be(0);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the resolver of the makes the sample uses, with the spellings of the curated makes of the reference data.
	/// </summary>
	/// <returns>The resolver of the sample makes.</returns>
	private static VehicleMakeResolver Makes() => VehicleMakeResolver.Create(
	[
		new VehicleMakeEntry("abarth", "Abarth", []),
		new VehicleMakeEntry("audi", "Audi", []),
		new VehicleMakeEntry("mercedes-benz", "Mercedes-Benz", ["Mercedes"]),
		new VehicleMakeEntry("tesla", "Tesla", []),
	]).Value;

	/// <summary>
	/// Parses a document with the sample makes.
	/// </summary>
	/// <param name="json">The document.</param>
	/// <returns>The parse result, which must be a success.</returns>
	private static OpenEvDataParse Parse(string json) => OpenEvDataParser.Parse(json, Makes()).Value;

	/// <summary>
	/// Parses the recording of six entries.
	/// </summary>
	/// <returns>The parse result.</returns>
	private static OpenEvDataParse ParseSample() => Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, SampleFixture)));
	#endregion
}
