using System.Globalization;
using System.Text.Json;
using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.Aggregates;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Parsing;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Upstream.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the answer of <see cref="RdwModelsRequest"/> into the car models of the curated makes (ADR-0048). The make of a row
///              is resolved through the curated makes and a row of another make is dropped and counted; the spellings of a model
///              that differ only in case, accents or punctuation (<see cref="VehicleTextKey"/>) become one model with the summed
///              registrations, the earliest first year and the latest last year, shown under the spelling with the most registrations
///              (the first in ordinal order on a tie); a leading make name, which the register repeats in the model, is removed. A
///              row that lacks a value is skipped and counted, never thrown, so one odd row cannot stop a refresh. An answer that
///              reaches the row limit may have been cut and is refused as a whole, because a published list with missing makes
///              would read as complete. The parser is pure: it reads no clock, file or network.
/// </summary>
public static class RdwModelsParser
{
	#region Constants
	/// <summary>
	/// The name of this data in failure messages.
	/// </summary>
	public const string What = "RDW open data"; // not-user-text: name of the source data in failure messages, logged and never shown

	/// <summary>
	/// The number of dropped makes the result lists.
	/// </summary>
	private const int TopUnresolvedMakeCount = 10;

	/// <summary>
	/// The number of digits of the year at the start of a date written <c>yyyyMMdd</c>.
	/// </summary>
	private const int YearDigits = 4;

	/// <summary>
	/// The earliest year that counts as a year of registration.
	/// </summary>
	private const int EarliestYear = 1900;

	/// <summary>
	/// The latest year that counts as a year of registration.
	/// </summary>
	private const int LatestYear = 2100;
	#endregion

	#region Static Instances
	/// <summary>
	/// The answer reached the row limit, so cars may be missing from it.
	/// </summary>
	public static readonly Error LimitReached = new("Rdw.LimitReached", "The RDW answer reached the row limit, so it may be cut."); // not-user-text: failure message for the log, the app shows its own text for the error code
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the RDW answer.
	/// </summary>
	/// <param name="json">The body of the answer: an array of objects with the text values <c>merk</c>, <c>handelsbenaming</c>, <c>n</c>, <c>first</c> and <c>last</c>.</param>
	/// <param name="makes">Resolves the make of each row to a curated make code.</param>
	/// <param name="rowLimit">The number of rows the request asked for; an answer with that many rows or more is refused.</param>
	/// <returns>The models with the counts of left-out rows; an <c>Rdw.BadResponse</c> failure when the text is missing or is not an array; <see cref="LimitReached"/> when the answer may be cut.</returns>
	public static Result<RdwModelsParse> Parse(string? json, VehicleMakeResolver makes, int rowLimit)
	{
		ArgumentNullException.ThrowIfNull(makes);
		if (string.IsNullOrWhiteSpace(json))
		{
			return Result.Failure<RdwModelsParse>(SourceFailures.BadResponse(UpstreamService.Rdw, What));
		}

		try
		{
			using var document = JsonDocument.Parse(json);
			var rows = document.RootElement;
			if (rows.ValueKind != JsonValueKind.Array)
			{
				return Result.Failure<RdwModelsParse>(SourceFailures.BadResponse(UpstreamService.Rdw, What));
			}

			return rows.GetArrayLength() >= rowLimit
				? Result.Failure<RdwModelsParse>(LimitReached)
				: Build(rows, makes);
		}
		catch (JsonException)
		{
			return Result.Failure<RdwModelsParse>(SourceFailures.BadResponse(UpstreamService.Rdw, What));
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads every row of the answer and merges the spellings of each model.
	/// </summary>
	/// <param name="rows">The array of rows.</param>
	/// <param name="makes">Resolves the make of each row.</param>
	/// <returns>The models and the counts.</returns>
	private static RdwModelsParse Build(JsonElement rows, VehicleMakeResolver makes)
	{
		var reading = new Reading(makes, MakePrefixes(makes));
		foreach (var row in rows.EnumerateArray())
		{
			reading.Add(row);
		}

		return reading.ToResult();
	}

	/// <summary>
	/// Lists, for each make code, the compact keys of every spelling the curated makes know for it, which a model name may start with.
	/// </summary>
	/// <param name="makes">The resolver, which keeps its entries.</param>
	/// <returns>The compact keys of the spellings of each make code.</returns>
	private static Dictionary<string, HashSet<string>> MakePrefixes(VehicleMakeResolver makes)
	{
		return makes.Entries.ToDictionary(
			entry => entry.Code,
			entry => (entry.Aliases ?? []).Append(entry.Code).Append(entry.Name).Select(VehicleTextKey.Compact).Where(key => key.Length > 0).ToHashSet(StringComparer.Ordinal),
			StringComparer.Ordinal);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The state of one reading of the answer: the models found so far by make and model key, the registrations of the
	///              makes that were dropped, and the counts of rows read, skipped and dropped.
	/// </summary>
	private sealed class Reading
	{
		#region Fields
		/// <summary>
		/// Resolves the make of a row.
		/// </summary>
		private readonly VehicleMakeResolver makes;

		/// <summary>
		/// The compact keys of the spellings of each make code.
		/// </summary>
		private readonly Dictionary<string, HashSet<string>> prefixes;

		/// <summary>
		/// The spellings of each model, by make code and model key.
		/// </summary>
		private readonly Dictionary<(string MakeCode, string Key), ModelGroup> models = [];

		/// <summary>
		/// The registrations of each dropped make as the register writes it.
		/// </summary>
		private readonly Dictionary<string, int> unresolved = new(StringComparer.Ordinal);

		/// <summary>
		/// The number of rows read.
		/// </summary>
		private int rowsRead;

		/// <summary>
		/// The number of rows skipped for a missing or unusable value.
		/// </summary>
		private int malformedRows;

		/// <summary>
		/// The number of rows dropped because their make is not curated.
		/// </summary>
		private int unresolvedRows;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Reading"/> class.
		/// </summary>
		/// <param name="makes">Resolves the make of a row.</param>
		/// <param name="prefixes">The compact keys of the spellings of each make code.</param>
		public Reading(VehicleMakeResolver makes, Dictionary<string, HashSet<string>> prefixes)
		{
			this.makes = makes;
			this.prefixes = prefixes;
		}
		#endregion

		#region Public Methods
		/// <summary>
		/// Reads one row: it joins its model, or is counted as skipped or dropped.
		/// </summary>
		/// <param name="row">The row.</param>
		public void Add(JsonElement row)
		{
			rowsRead++;
			var make = JsonValues.Text(row, "merk")?.Trim();
			var registrations = Registrations(row);
			if (string.IsNullOrEmpty(make) || registrations is null)
			{
				malformedRows++;
				return;
			}

			var code = makes.Resolve(make);
			if (code is null)
			{
				unresolvedRows++;
				unresolved[make] = unresolved.GetValueOrDefault(make) + registrations.Value;
				return;
			}

			var name = ModelName(JsonValues.Text(row, "handelsbenaming"), prefixes[code]);
			if (name is null)
			{
				malformedRows++;
				return;
			}

			var key = (code, VehicleTextKey.Create(name));
			if (!models.TryGetValue(key, out var group))
			{
				group = new ModelGroup();
				models[key] = group;
			}

			group.Add(name, registrations.Value, Year(row, "first"), Year(row, "last"));
		}

		/// <summary>
		/// Makes the result of the reading.
		/// </summary>
		/// <returns>The models in their published order, and the counts.</returns>
		public RdwModelsParse ToResult()
		{
			var entries = models
				.Select(pair => pair.Value.ToEntry(pair.Key.MakeCode))
				.OrderBy(entry => entry.MakeCode, StringComparer.Ordinal)
				.ThenByDescending(entry => entry.Registrations)
				.ThenBy(entry => entry.Name, StringComparer.Ordinal)
				.ToList();
			return new RdwModelsParse(entries, rowsRead, malformedRows, unresolvedRows, TopUnresolved(unresolved));
		}
		#endregion

		#region Private Helpers
		/// <summary>
		/// Cleans the model name of a row: single spaces, and without the make the register repeats at its start.
		/// </summary>
		/// <param name="text">The model as the register writes it.</param>
		/// <param name="makeSpellings">The compact keys of the spellings of the make.</param>
		/// <returns>The name, or <see langword="null"/> when it is empty, holds no letter or digit, or is longer than a vehicle model may be.</returns>
		private static string? ModelName(string? text, HashSet<string> makeSpellings)
		{
			var words = (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			var start = 0;
			for (var length = words.Length - 1; length >= 1; length--)
			{
				if (makeSpellings.Contains(VehicleTextKey.Compact(string.Join(' ', words.Take(length)))))
				{
					start = length;
					break;
				}
			}

			var name = string.Join(' ', words.Skip(start));
			return VehicleTextKey.Create(name).Length == 0 || name.Length > Vehicle.ModelMaximumLength ? null : name;
		}

		/// <summary>
		/// Reads the number of cars of a row.
		/// </summary>
		/// <param name="row">The row.</param>
		/// <returns>The count, or <see langword="null"/> when it is missing, not a whole number, below one or too large.</returns>
		private static int? Registrations(JsonElement row)
		{
			var count = JsonValues.Number(row, "n");
			return count is >= 1 and <= int.MaxValue && double.IsInteger(count.Value) ? (int)count.Value : null;
		}

		/// <summary>
		/// Reads the year of a date written <c>yyyyMMdd</c>.
		/// </summary>
		/// <param name="row">The row.</param>
		/// <param name="name">The name of the date property.</param>
		/// <returns>The year, or <see langword="null"/> when the date is missing or its year is not plausible.</returns>
		private static int? Year(JsonElement row, string name)
		{
			var date = JsonValues.Text(row, name);
			return date is { Length: >= YearDigits }
				&& int.TryParse(date.AsSpan(0, YearDigits), NumberStyles.None, CultureInfo.InvariantCulture, out var year)
				&& year is >= EarliestYear and <= LatestYear
					? year
					: null;
		}

		/// <summary>
		/// Lists the dropped makes with the most registrations.
		/// </summary>
		/// <param name="unresolved">The registrations of each dropped make as the register writes it.</param>
		/// <returns>The makes as <c>NAME=registrations</c>, the largest first, at most ten.</returns>
		private static List<string> TopUnresolved(Dictionary<string, int> unresolved)
		{
			var largest = unresolved
				.OrderByDescending(pair => pair.Value)
				.ThenBy(pair => pair.Key, StringComparer.Ordinal)
				.Take(TopUnresolvedMakeCount);
			return largest.Select(pair => $"{pair.Key}={pair.Value}").ToList(); // not-user-text: diagnostic of the refresh run, logged and never shown
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The spellings of one model of one make while the rows are read: it sums the registrations, keeps the earliest and
	///              latest year, and tells which spelling to show.
	/// </summary>
	private sealed class ModelGroup
	{
		#region Fields
		/// <summary>
		/// The registrations of each spelling.
		/// </summary>
		private readonly Dictionary<string, int> spellings = new(StringComparer.Ordinal);

		/// <summary>
		/// The earliest year of first registration.
		/// </summary>
		private int? firstYear;

		/// <summary>
		/// The latest year of last registration.
		/// </summary>
		private int? lastYear;
		#endregion

		#region Public Methods
		/// <summary>
		/// Adds the row of one spelling.
		/// </summary>
		/// <param name="name">The spelling.</param>
		/// <param name="registrations">The cars of the spelling.</param>
		/// <param name="first">The year of the first registration, or <see langword="null"/>.</param>
		/// <param name="last">The year of the last registration, or <see langword="null"/>.</param>
		public void Add(string name, int registrations, int? first, int? last)
		{
			spellings[name] = spellings.GetValueOrDefault(name) + registrations;
			firstYear = Earliest(firstYear, first);
			lastYear = Latest(lastYear, last);
		}

		/// <summary>
		/// Makes the model of the group.
		/// </summary>
		/// <param name="makeCode">The code of the make.</param>
		/// <returns>The model, shown under the spelling with the most registrations; the first in ordinal order on a tie. The count saturates at the largest whole number.</returns>
		public VehicleModelEntry ToEntry(string makeCode)
		{
			var shown = spellings.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).First().Key;
			var total = (int)Math.Min(spellings.Values.Sum(count => (long)count), int.MaxValue);
			return new VehicleModelEntry(makeCode, shown, firstYear, lastYear, total);
		}
		#endregion

		#region Private Helpers
		/// <summary>
		/// Picks the earlier of two optional years.
		/// </summary>
		/// <param name="current">The year so far.</param>
		/// <param name="other">The year of the new row.</param>
		/// <returns>The earlier year; the one that exists when only one does.</returns>
		private static int? Earliest(int? current, int? other) => current is { } year && (other is not { } candidate || year <= candidate) ? year : other ?? current;

		/// <summary>
		/// Picks the later of two optional years.
		/// </summary>
		/// <param name="current">The year so far.</param>
		/// <param name="other">The year of the new row.</param>
		/// <returns>The later year; the one that exists when only one does.</returns>
		private static int? Latest(int? current, int? other) => current is { } year && (other is not { } candidate || year >= candidate) ? year : other ?? current;
		#endregion
	}
	#endregion
}
