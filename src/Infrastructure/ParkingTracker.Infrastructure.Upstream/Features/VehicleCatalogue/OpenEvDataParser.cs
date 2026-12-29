using System.Text.Json;
using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.Aggregates;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Charging;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Parsing;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Upstream.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns <c>data/ev-data.json</c> of Open EV Data (the v1 layout, pinned to a commit) into car rows. Only entries of
///              the type <c>car</c> are kept. An entry that lacks a required value is skipped and counted, never thrown, so one bad
///              entry cannot stop a refresh; only a file that is not the expected layout is a failure. A value above the limit that
///              the vehicle domain accepts (or above a plausible limit where the domain has none) makes the entry malformed, and a
///              second entry with an identifier already seen is a duplicate that is skipped and counted.
/// </summary>
public static class OpenEvDataParser
{
	#region Constants
	/// <summary>
	/// The name of this data in failure messages.
	/// </summary>
	public const string What = "Open EV Data"; // not-user-text: name of the source data in failure messages, logged and never shown

	/// <summary>
	/// The vehicle type that is imported.
	/// </summary>
	private const string CarType = "car";

	/// <summary>
	/// The earliest release year that counts as a year.
	/// </summary>
	private const int EarliestReleaseYear = 1990;

	/// <summary>
	/// The latest release year that counts as a year.
	/// </summary>
	private const int LatestReleaseYear = 2100;

	/// <summary>
	/// The largest charging power in kW that counts as plausible for a car.
	/// </summary>
	private const double MaximumPowerKw = 1000;

	/// <summary>
	/// The largest consumption in kWh per 100 km that counts as plausible for a car.
	/// </summary>
	private const double MaximumConsumptionKwhPer100Km = 1000;

	/// <summary>
	/// The byte order mark that some editors put in front of a UTF-8 file, which the JSON reader does not accept.
	/// </summary>
	private const char ByteOrderMark = '﻿';
	#endregion

	#region Static Instances
	/// <summary>
	/// The plugs of the AC ports that have a connector value.
	/// </summary>
	private static readonly Dictionary<string, ChargingConnector> AcPlugs = new(StringComparer.OrdinalIgnoreCase)
	{
		["type1"] = ChargingConnector.Type1,
		["type2"] = ChargingConnector.Type2,
	};

	/// <summary>
	/// The plugs of the DC ports that have a connector value; the Tesla Supercharger port <c>tesla_suc</c> has none.
	/// </summary>
	private static readonly Dictionary<string, ChargingConnector> DcPlugs = new(StringComparer.OrdinalIgnoreCase)
	{
		["ccs"] = ChargingConnector.Ccs,
		["tesla_ccs"] = ChargingConnector.Ccs,
		["chademo"] = ChargingConnector.Chademo,
	};
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the Open EV Data file.
	/// </summary>
	/// <param name="json">The content of <c>data/ev-data.json</c>.</param>
	/// <param name="makes">Resolves the brand of each car to a make code.</param>
	/// <returns>The cars with the counts of left-out entries, or an <c>OpenEvData.BadResponse</c> failure when the text is missing or the file has no <c>data</c> array.</returns>
	public static Result<OpenEvDataParse> Parse(string? json, VehicleMakeResolver makes)
	{
		ArgumentNullException.ThrowIfNull(makes);
		if (string.IsNullOrWhiteSpace(json))
		{
			return Result.Failure<OpenEvDataParse>(SourceFailures.BadResponse(UpstreamService.OpenEvData, What));
		}

		try
		{
			using var document = JsonDocument.Parse(json.TrimStart(ByteOrderMark));
			var entries = JsonValues.Property(document.RootElement, "data");
			if (entries.ValueKind != JsonValueKind.Array)
			{
				return Result.Failure<OpenEvDataParse>(SourceFailures.BadResponse(UpstreamService.OpenEvData, What));
			}

			var rows = new List<EvSpecification>();
			var seen = new HashSet<Guid>();
			var malformed = 0;
			var nonCars = 0;
			var duplicates = 0;
			foreach (var entry in entries.EnumerateArray())
			{
				var type = JsonValues.Text(entry, "vehicle_type");
				if (type is not null && !string.Equals(type, CarType, StringComparison.OrdinalIgnoreCase))
				{
					nonCars++;
				}
				else if (type is not null && ToRow(entry, makes) is { } row)
				{
					if (seen.Add(row.OevId))
					{
						rows.Add(row);
					}
					else
					{
						duplicates++;
					}
				}
				else
				{
					malformed++;
				}
			}

			return new OpenEvDataParse(rows, malformed, nonCars, duplicates);
		}
		catch (JsonException)
		{
			return Result.Failure<OpenEvDataParse>(SourceFailures.BadResponse(UpstreamService.OpenEvData, What));
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Converts an entry into a car row.
	/// </summary>
	/// <param name="entry">The entry object.</param>
	/// <param name="makes">Resolves the brand to a make code.</param>
	/// <returns>The row, or <see langword="null"/> when the identifier, brand, model, release year or usable battery is missing or invalid.</returns>
	private static EvSpecification? ToRow(JsonElement entry, VehicleMakeResolver makes)
	{
		var brand = JsonValues.Text(entry, "brand")?.Trim();
		var model = JsonValues.Text(entry, "model")?.Trim();
		var battery = JsonValues.Number(entry, "usable_battery_size");
		var year = ExactInteger(JsonValues.Number(entry, "release_year"));
		var ac = JsonValues.Property(entry, "ac_charger");
		var dc = JsonValues.Property(entry, "dc_charger");
		var consumption = JsonValues.Property(entry, "energy_consumption");
		var acMax = Positive(JsonValues.Number(ac, "max_power"));
		var dcMax = Positive(JsonValues.Number(dc, "max_power"));
		var average = Positive(JsonValues.Number(consumption, "average_consumption"));
		var range = Positive(JsonValues.Number(consumption, "range"));
		if (!Guid.TryParse(JsonValues.Text(entry, "id"), out var id)
			|| string.IsNullOrEmpty(brand)
			|| string.IsNullOrEmpty(model)
			|| year is not (>= EarliestReleaseYear and <= LatestReleaseYear)
			|| battery is not (> 0 and <= Vehicle.MaximumBatteryKwh)
			|| acMax > MaximumPowerKw
			|| dcMax > MaximumPowerKw
			|| average > MaximumConsumptionKwhPer100Km
			|| range > Vehicle.MaximumRangeKm)
		{
			return null;
		}

		var acPorts = Ports(ac);
		var dcPorts = Ports(dc);
		return new EvSpecification(
			id,
			brand,
			makes.Resolve(brand),
			model,
			JsonValues.Text(entry, "variant")?.Trim() ?? string.Empty,
			year.Value,
			battery.Value,
			Plugs(acPorts, AcPlugs),
			acPorts,
			acMax,
			Plugs(dcPorts, DcPlugs),
			dcPorts,
			dcMax,
			average,
			range is { } kilometres ? (int)Math.Round(kilometres, MidpointRounding.AwayFromZero) : null);
	}

	/// <summary>
	/// Reads the port names of a charger object.
	/// </summary>
	/// <param name="charger">The <c>ac_charger</c> or <c>dc_charger</c> object, or an undefined element.</param>
	/// <returns>The port names as written; empty when the charger or its ports are missing.</returns>
	private static string[] Ports(JsonElement charger)
	{
		var ports = JsonValues.Property(charger, "ports");
		return ports.ValueKind == JsonValueKind.Array
			? [.. ports.EnumerateArray().Where(port => port.ValueKind == JsonValueKind.String).Select(port => port.GetString()!)]
			: [];
	}

	/// <summary>
	/// Maps port names to the plugs that have a connector value.
	/// </summary>
	/// <param name="ports">The port names as written.</param>
	/// <param name="plugs">The plugs of the kind of charger.</param>
	/// <returns>The plugs in port order, each once; a port without a connector value is left out.</returns>
	private static ChargingConnector[] Plugs(string[] ports, Dictionary<string, ChargingConnector> plugs)
	{
		return [.. ports.Where(plugs.ContainsKey).Select(port => plugs[port]).Distinct()];
	}

	/// <summary>
	/// Treats a number that is zero, negative or not finite as not known. A source can write "Infinity" as text or a number too large
	/// for a <see cref="double"/>, and neither says anything about the car.
	/// </summary>
	/// <param name="value">The number, or <see langword="null"/>.</param>
	/// <returns>The number when it is finite and above zero; otherwise <see langword="null"/>.</returns>
	private static double? Positive(double? value) => value is { } number && number > 0 && double.IsFinite(number) ? number : null;

	/// <summary>
	/// Reads a number that must have no fraction, such as a year.
	/// </summary>
	/// <param name="value">The number, or <see langword="null"/>.</param>
	/// <returns>The whole number; <see langword="null"/> when the number is missing, has a fraction or does not fit.</returns>
	private static int? ExactInteger(double? value)
	{
		return value is { } number && double.IsInteger(number) && Math.Abs(number) < int.MaxValue ? (int)number : null;
	}
	#endregion
}
