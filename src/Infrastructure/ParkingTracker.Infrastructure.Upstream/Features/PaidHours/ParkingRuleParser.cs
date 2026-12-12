using System.Globalization;
using System.Text.Json;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Parsing;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Upstream.Features.PaidHours;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Turns the Brussels Mobility parking rules answer into the rule in force per zone code. Inactive, disabled and
///              not yet active rules are left out; when several rules of a zone are in force, the one that started last wins.
///              Dates are compared as ISO 8601 text against the current instant in UTC, as the first version of the app did.
/// </summary>
public static class ParkingRuleParser
{
	#region Constants
	/// <summary>
	/// The name of this data in failure messages.
	/// </summary>
	public const string What = "parking rules"; // not-user-text: name of the source data in failure messages, logged and never shown
	#endregion

	#region Static Instances
	/// <summary>
	/// The property of a rule for each day of the week.
	/// </summary>
	private static readonly (string Key, DayOfWeek Day)[] DayKeys =
	[
		("mo", DayOfWeek.Monday),
		("tu", DayOfWeek.Tuesday),
		("we", DayOfWeek.Wednesday),
		("th", DayOfWeek.Thursday),
		("fr", DayOfWeek.Friday),
		("sa", DayOfWeek.Saturday),
		("so", DayOfWeek.Sunday),
	];

	/// <summary>
	/// The zone type for each type text of the source.
	/// </summary>
	private static readonly Dictionary<string, ZoneType> ZoneTypes = new(StringComparer.Ordinal)
	{
		["FREE"] = ZoneType.Free,
		["PAYABLE"] = ZoneType.Payable,
		["DEROGATION"] = ZoneType.Derogation,
		["DISK"] = ZoneType.Disk,
		["RESIDENTS"] = ZoneType.Residents,
		["RESERVED"] = ZoneType.Reserved,
	};
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the answer of the rules request.
	/// </summary>
	/// <param name="json">Response body of the parking rules request.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>The rules in force by zone code, or a <c>ParkingRules.BadResponse</c> failure.</returns>
	public static Result<IReadOnlyDictionary<string, ParkingRule>> Parse(string json, DateTimeOffset now)
	{
		var instant = UtcInstant(now);
		return GeoJson.ReadFeatures<IReadOnlyDictionary<string, ParkingRule>>(json, UpstreamService.ParkingRules, What, FeatureFilter.All, features =>
		{
			var rules = new Dictionary<string, (JsonElement Properties, string ActiveFrom)>(StringComparer.Ordinal);
			foreach (var properties in features.Select(GeoJson.Properties).Where(p => IsCandidate(p) && IsRuleInForce(JsonValues.Text(p, "active_from"), JsonValues.Text(p, "disabled_on"), instant)))
			{
				var code = JsonValues.Text(properties, "code")!;
				var activeFrom = JsonValues.Text(properties, "active_from") ?? string.Empty;
				if (!rules.TryGetValue(code, out var previous) || string.CompareOrdinal(activeFrom, previous.ActiveFrom) > 0)
				{
					rules[code] = (properties, activeFrom);
				}
			}

			return rules.ToDictionary(entry => entry.Key, entry => ToRule(entry.Value.Properties), StringComparer.Ordinal);
		});
	}

	/// <summary>
	/// Reads the answer of the rules request without looking at the clock.
	/// </summary>
	/// <param name="json">Response body of the parking rules request.</param>
	/// <returns>
	/// Every rule that has a zone code and is not switched off, in the order of the answer, or a <c>ParkingRules.BadResponse</c> failure.
	/// Unlike <see cref="Parse"/>, it builds every such rule, so one malformed rule that is not in force fails the whole answer.
	/// </returns>
	public static Result<IReadOnlyList<ParkingRuleCandidate>> ParseCandidates(string json)
	{
		return GeoJson.ReadFeatures<IReadOnlyList<ParkingRuleCandidate>>(json, UpstreamService.ParkingRules, What, FeatureFilter.All, features => features
			.Select(GeoJson.Properties)
			.Where(IsCandidate)
			.Select(properties => new ParkingRuleCandidate(
				JsonValues.Text(properties, "code")!,
				ToRule(properties),
				JsonValues.Text(properties, "active_from"),
				JsonValues.Text(properties, "disabled_on")))
			.ToList());
	}

	/// <summary>
	/// Keeps the rules in force at a moment, by zone code. When several rules of a zone are in force, the one that started last wins.
	/// </summary>
	/// <param name="candidates">The candidates returned by <see cref="ParseCandidates"/>.</param>
	/// <param name="now">The current moment, compared in UTC as ISO text with the rule validity.</param>
	/// <returns>The rules in force by zone code.</returns>
	public static IReadOnlyDictionary<string, ParkingRule> InForce(IReadOnlyList<ParkingRuleCandidate> candidates, DateTimeOffset now)
	{
		var instant = UtcInstant(now);
		var rules = new Dictionary<string, (ParkingRule Rule, string ActiveFrom)>(StringComparer.Ordinal);
		foreach (var candidate in candidates.Where(candidate => IsInForce(candidate, instant)))
		{
			var activeFrom = candidate.ActiveFrom ?? string.Empty;
			if (!rules.TryGetValue(candidate.Code, out var previous) || string.CompareOrdinal(activeFrom, previous.ActiveFrom) > 0)
			{
				rules[candidate.Code] = (candidate.Rule, activeFrom);
			}
		}

		return rules.ToDictionary(entry => entry.Key, entry => entry.Value.Rule, StringComparer.Ordinal);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Determines whether a feature has a zone code and is not switched off, whatever the moment.
	/// </summary>
	/// <param name="properties">The properties of the feature.</param>
	/// <returns><see langword="true"/> when the feature is a candidate; otherwise <see langword="false"/>.</returns>
	private static bool IsCandidate(JsonElement properties)
	{
		return !string.IsNullOrEmpty(JsonValues.Text(properties, "code")) && !JsonValues.IsNumber(properties, "active", 0);
	}

	/// <summary>
	/// Determines whether the rule is in force at the instant.
	/// </summary>
	/// <param name="candidate">The candidate rule.</param>
	/// <param name="instant">Current instant as ISO text, compared with the rule validity.</param>
	/// <returns><see langword="true"/> when the rule is in force at the instant; otherwise <see langword="false"/>.</returns>
	private static bool IsInForce(ParkingRuleCandidate candidate, string instant)
	{
		return IsRuleInForce(candidate.ActiveFrom, candidate.DisabledOn, instant);
	}

	/// <summary>
	/// Determines whether a rule with these validity dates is in force at the instant; the one rule shared by the composed and the split reading.
	/// </summary>
	/// <param name="activeFrom">ISO text of the moment the rule starts, or <see langword="null"/>.</param>
	/// <param name="disabledOn">ISO text of the moment the rule stops, or <see langword="null"/>.</param>
	/// <param name="instant">Current instant as ISO text.</param>
	/// <returns><see langword="true"/> when the rule is in force; otherwise <see langword="false"/>.</returns>
	private static bool IsRuleInForce(string? activeFrom, string? disabledOn, string instant)
	{
		return !(!string.IsNullOrEmpty(disabledOn) && string.CompareOrdinal(disabledOn, instant) <= 0)
			&& !(!string.IsNullOrEmpty(activeFrom) && string.CompareOrdinal(activeFrom, instant) > 0);
	}

	/// <summary>
	/// Formats a moment as the UTC ISO instant in which rules are compared.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <returns>The instant as ISO 8601 text.</returns>
	private static string UtcInstant(DateTimeOffset now) => now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

	/// <summary>
	/// Converts the properties of a feature into a rule.
	/// </summary>
	/// <param name="properties">The properties of the feature.</param>
	/// <returns>Parking rule read from the feature properties.</returns>
	private static ParkingRule ToRule(JsonElement properties)
	{
		var type = JsonValues.Text(properties, "type");
		return new ParkingRule(
			type is not null && ZoneTypes.TryGetValue(type, out var zoneType) ? zoneType : null,
			JsonValues.Text(properties, "name"),
			DayKeys.Where(day => JsonValues.IsNumber(properties, day.Key, 1)).Select(day => day.Day).ToHashSet(),
			JsonValues.Text(properties, "start_hour"),
			JsonValues.Text(properties, "end_hour"),
			JsonValues.IsNumber(properties, "special_day", 1),
			JsonValues.DecimalNumber(properties, "charge60"),
			(int?)JsonValues.Number(properties, "free_time"),
			(int?)JsonValues.Number(properties, "max_time"),
			JsonValues.DecimalNumber(properties, "fee"));
	}
	#endregion
}
