using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Parsing;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Upstream.Features.Zones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Turns the Brussels Mobility roadworks and traffic-event answers into the items that are running at a moment.
///              Dates are compared as text, as the first version of the app did: roadworks days as <c>yyyy-MM-dd</c> against
///              today's local date, event times as ISO 8601 text against the current instant in UTC.
/// </summary>
public static partial class WorkItemParser
{
	#region Constants
	/// <summary>
	/// The name of the roadworks data in failure messages.
	/// </summary>
	public const string RoadworksWhat = "roadworks";

	/// <summary>
	/// The name of the traffic events data in failure messages.
	/// </summary>
	public const string EventsWhat = "traffic events"; // not-user-text: name of the source data in failure messages, logged and never shown

	/// <summary>
	/// The length of an ISO date.
	/// </summary>
	private const int IsoDateLength = 10;
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the roadworks answer.
	/// </summary>
	/// <param name="json">Response body of the roadworks request.</param>
	/// <param name="now">The current moment on the clock of the device; its local date decides which sites are running.</param>
	/// <returns>The sites running today, or a <c>Mobility.BadResponse</c> failure.</returns>
	public static Result<IReadOnlyList<WorkItem>> ParseRoadworks(string json, DateTimeOffset now)
	{
		var today = LocalDate(now);
		return GeoJson.ReadFeatures<IReadOnlyList<WorkItem>>(json, UpstreamService.Mobility, RoadworksWhat, FeatureFilter.WithGeometry, features => features
			.Where(feature => IsSiteRunning(ReadSiteDays(feature), today))
			.Select(feature => ToSite(feature).Item)
			.ToList());
	}

	/// <summary>
	/// Reads the roadworks answer without looking at the clock.
	/// </summary>
	/// <param name="json">Response body of the roadworks request.</param>
	/// <returns>
	/// Every site with a geometry, with its first and last day, or a <c>Mobility.BadResponse</c> failure. Unlike <see cref="ParseRoadworks"/>,
	/// it builds every site, so one malformed site that is not running fails the whole answer.
	/// </returns>
	public static Result<IReadOnlyList<WorkItemCandidate>> ParseRoadworkCandidates(string json)
	{
		return GeoJson.ReadFeatures<IReadOnlyList<WorkItemCandidate>>(json, UpstreamService.Mobility, RoadworksWhat, FeatureFilter.WithGeometry, features => features
			.Select(ToSite)
			.ToList());
	}

	/// <summary>
	/// Keeps the sites running on the local date of a moment.
	/// </summary>
	/// <param name="candidates">The candidates returned by <see cref="ParseRoadworkCandidates"/>.</param>
	/// <param name="now">The current moment on the clock of the device; its local date decides which sites are running.</param>
	/// <returns>The sites running that day.</returns>
	public static IReadOnlyList<WorkItem> RoadworksInForce(IReadOnlyList<WorkItemCandidate> candidates, DateTimeOffset now)
	{
		var today = LocalDate(now);
		return candidates
			.Where(candidate => IsSiteRunning(new SiteDays(candidate.StartsAt, candidate.EndsAt), today))
			.Select(candidate => candidate.Item)
			.ToList();
	}

	/// <summary>
	/// Reads the traffic events answer.
	/// </summary>
	/// <param name="json">Response body of the traffic events request.</param>
	/// <param name="now">The current moment; events that ended or have not started at it are left out.</param>
	/// <returns>The events running now, or a <c>Mobility.BadResponse</c> failure.</returns>
	public static Result<IReadOnlyList<WorkItem>> ParseEvents(string json, DateTimeOffset now)
	{
		var instant = UtcInstant(now);

		// ToEvent returns null only for a switched-off event, which IsEventRunning has already left out.
		return GeoJson.ReadFeatures<IReadOnlyList<WorkItem>>(json, UpstreamService.Mobility, EventsWhat, FeatureFilter.WithGeometry, features => features
			.Where(feature => IsEventRunning(ReadEventTimes(feature), instant))
			.Select(feature => ToEvent(feature)!.Item)
			.ToList());
	}

	/// <summary>
	/// Reads the traffic events answer without looking at the clock.
	/// </summary>
	/// <param name="json">Response body of the traffic events request.</param>
	/// <returns>
	/// Every event with a geometry that is not switched off, with its start and end instants, or a <c>Mobility.BadResponse</c> failure.
	/// Unlike <see cref="ParseEvents"/>, it builds every such event, so one malformed event that is not running fails the whole answer.
	/// </returns>
	public static Result<IReadOnlyList<WorkItemCandidate>> ParseEventCandidates(string json)
	{
		return GeoJson.ReadFeatures<IReadOnlyList<WorkItemCandidate>>(json, UpstreamService.Mobility, EventsWhat, FeatureFilter.WithGeometry, features => features
			.Select(ToEvent)
			.OfType<WorkItemCandidate>()
			.ToList());
	}

	/// <summary>
	/// Keeps the events running at a moment.
	/// </summary>
	/// <param name="candidates">The candidates returned by <see cref="ParseEventCandidates"/>.</param>
	/// <param name="now">The current moment, compared in UTC as ISO text with the event period.</param>
	/// <returns>The events running at that moment.</returns>
	public static IReadOnlyList<WorkItem> EventsInForce(IReadOnlyList<WorkItemCandidate> candidates, DateTimeOffset now)
	{
		var instant = UtcInstant(now);
		return candidates
			.Where(candidate => IsEventRunning(new EventTimes(candidate.StartsAt, candidate.EndsAt, false), instant))
			.Select(candidate => candidate.Item)
			.ToList();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Matches a date written as day/month/year at the start of a text.
	/// </summary>
	/// <returns>The compiled expression with the groups <c>day</c>, <c>month</c> and <c>year</c>.</returns>
	[GeneratedRegex("^(?<day>[0-9]{2})/(?<month>[0-9]{2})/(?<year>[0-9]{4})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex DayMonthYear();

	/// <summary>
	/// Formats the local date of a moment, the form in which sites are compared.
	/// </summary>
	/// <param name="now">The current moment on the clock of the device.</param>
	/// <returns>The date as <c>yyyy-MM-dd</c>.</returns>
	private static string LocalDate(DateTimeOffset now) => now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

	/// <summary>
	/// Formats a moment as the UTC ISO instant in which events are compared.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <returns>The instant as ISO 8601 text.</returns>
	private static string UtcInstant(DateTimeOffset now) => now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

	/// <summary>
	/// Determines whether a site is running on a day; the one rule shared by the composed and the split reading.
	/// </summary>
	/// <param name="days">The first and last day of the site.</param>
	/// <param name="today">Today's date as ISO text.</param>
	/// <returns><see langword="true"/> when the site is running; otherwise <see langword="false"/>.</returns>
	private static bool IsSiteRunning(SiteDays days, string today)
	{
		return !((days.End is not null && string.CompareOrdinal(days.End, today) < 0) || (days.Start is not null && string.CompareOrdinal(days.Start, today) > 0));
	}

	/// <summary>
	/// Determines whether an event is running at an instant; the one rule shared by the composed and the split reading.
	/// </summary>
	/// <param name="times">The switch and the start and end instants of the event.</param>
	/// <param name="instant">The current instant as ISO text.</param>
	/// <returns><see langword="true"/> when the event is running; otherwise <see langword="false"/>.</returns>
	private static bool IsEventRunning(EventTimes times, string instant)
	{
		return !times.Inactive
			&& !(!string.IsNullOrEmpty(times.End) && string.CompareOrdinal(times.End, instant) < 0)
			&& !(!string.IsNullOrEmpty(times.Start) && string.CompareOrdinal(times.Start, instant) > 0);
	}

	/// <summary>
	/// Reads only the days of a site, so it can be filtered before it is built.
	/// </summary>
	/// <param name="feature">The GeoJSON feature object.</param>
	/// <returns>The first and last day as ISO text.</returns>
	private static SiteDays ReadSiteDays(JsonElement feature)
	{
		var properties = GeoJson.Properties(feature);
		return new SiteDays(ParseDayMonthYear(JsonValues.Text(properties, "str_start_date")), ParseDayMonthYear(JsonValues.Text(properties, "str_end_date")));
	}

	/// <summary>
	/// Reads only the switch and the times of an event, so it can be filtered before it is built.
	/// </summary>
	/// <param name="feature">The GeoJSON feature object.</param>
	/// <returns>The switch and the start and end instants as ISO text.</returns>
	private static EventTimes ReadEventTimes(JsonElement feature)
	{
		var properties = GeoJson.Properties(feature);
		return new EventTimes(JsonValues.Text(properties, "start_time"), JsonValues.Text(properties, "end_time"), JsonValues.Property(properties, "is_active").ValueKind == JsonValueKind.False);
	}

	/// <summary>
	/// Converts a feature of the sites layer into a work item.
	/// </summary>
	/// <param name="feature">The GeoJSON feature object.</param>
	/// <returns>The site with its first and last day.</returns>
	private static WorkItemCandidate ToSite(JsonElement feature)
	{
		var properties = GeoJson.Properties(feature);
		var (start, end) = ReadSiteDays(feature);
		var title = FirstNonEmpty(JsonValues.Text(properties, "nature_fr")) ?? string.Empty;
		var where = FirstNonEmpty(JsonValues.Text(properties, "road_impl_fr"), JsonValues.Text(properties, "nom_fr")) ?? string.Empty;
		var text = new WorkText(title, where, JsonValues.Text(properties, "pilote_fr") ?? string.Empty, JsonValues.Text(properties, "link_fr") ?? string.Empty);
		return new WorkItemCandidate(Create(feature, WorkKind.Works, text, new WorkPeriod(start, end)), start, end);
	}

	/// <summary>
	/// Converts a feature of the events layer into a work item.
	/// </summary>
	/// <param name="feature">The GeoJSON feature object.</param>
	/// <returns>The event with its start and end instants, or <see langword="null"/> when it is switched off.</returns>
	private static WorkItemCandidate? ToEvent(JsonElement feature)
	{
		var properties = GeoJson.Properties(feature);
		var (startTime, endTime, inactive) = ReadEventTimes(feature);
		if (inactive)
		{
			return null;
		}

		var title = (FirstNonEmpty(JsonValues.Text(properties, "type_fr")) ?? string.Empty).Trim();
		var until = string.IsNullOrEmpty(endTime) ? null : endTime[..Math.Min(IsoDateLength, endTime.Length)];
		var from = string.IsNullOrEmpty(startTime) ? null : startTime[..Math.Min(IsoDateLength, startTime.Length)];
		var text = new WorkText(title, FirstNonEmpty(JsonValues.Text(properties, "location_fr")) ?? string.Empty, JsonValues.Text(properties, "consequences_fr") ?? string.Empty, string.Empty);
		return new WorkItemCandidate(Create(feature, WorkKind.Event, text, new WorkPeriod(from, until)), startTime, endTime);
	}

	/// <summary>
	/// Creates a work item from the parts the callers read.
	/// </summary>
	/// <param name="feature">The GeoJSON feature object.</param>
	/// <param name="kind">Kind of work item.</param>
	/// <param name="text">What the item says about itself.</param>
	/// <param name="period">The first and last day of the item.</param>
	/// <returns>The work item.</returns>
	private static WorkItem Create(JsonElement feature, WorkKind kind, WorkText text, WorkPeriod period)
	{
		if (GeoJson.IsPointShaped(feature))
		{
			var points = GeoJson.ReadPoints(feature).Select(WebMercator.ToGeo).ToList();
			return new WorkItem(kind, points, null, text.Title, text.Where, period.To, period.From, text.By, text.Link);
		}

		return new WorkItem(kind, null, GeoJson.ReadShape(feature), text.Title, text.Where, period.To, period.From, text.By, text.Link);
	}

	/// <summary>
	/// Converts a date written as day, month and year into the ISO form.
	/// </summary>
	/// <param name="text">The text to read.</param>
	/// <returns>The ISO date, or <see langword="null"/> when the text is not such a date.</returns>
	private static string? ParseDayMonthYear(string? text)
	{
		var match = DayMonthYear().Match(text ?? string.Empty);
		return match.Success ? $"{match.Groups["year"].Value}-{match.Groups["month"].Value}-{match.Groups["day"].Value}" : null;
	}

	/// <summary>
	/// Picks the first value that is not empty.
	/// </summary>
	/// <param name="values">Candidate texts, in order of preference.</param>
	/// <returns>The first non-empty value, or <see langword="null"/> when there is none.</returns>
	private static string? FirstNonEmpty(params string?[] values) => values.FirstOrDefault(value => !string.IsNullOrEmpty(value));
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 11-2026
	/// Purpose     : The words of a work item, read from whichever fields the roadworks or event layer fills.
	/// </summary>
	/// <param name="Title">What it is.</param>
	/// <param name="Where">Where it is, in words.</param>
	/// <param name="By">Who runs it, or what it changes.</param>
	/// <param name="Link">Address of a page with details, or empty.</param>
	private sealed record WorkText(string Title, string Where, string By, string Link);

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The first and last day of a site as ISO dates, the only fields that decide whether it is running.
	/// </summary>
	/// <param name="Start">The first day, or <see langword="null"/>.</param>
	/// <param name="End">The last day, or <see langword="null"/>.</param>
	private sealed record SiteDays(string? Start, string? End);

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The switch and the start and end instants of an event, the only fields that decide whether it is running.
	/// </summary>
	/// <param name="Start">ISO text of the start, or <see langword="null"/>.</param>
	/// <param name="End">ISO text of the end, or <see langword="null"/>.</param>
	/// <param name="Inactive">Whether the source switched the event off.</param>
	private sealed record EventTimes(string? Start, string? End, bool Inactive);

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 11-2026
	/// Purpose     : The days a work item runs, kept as ISO text because the parser compares dates as text.
	/// </summary>
	/// <param name="From">The first day as ISO text, or <see langword="null"/>.</param>
	/// <param name="To">The last day as ISO text, or <see langword="null"/>.</param>
	private sealed record WorkPeriod(string? From, string? To);
	#endregion
}
