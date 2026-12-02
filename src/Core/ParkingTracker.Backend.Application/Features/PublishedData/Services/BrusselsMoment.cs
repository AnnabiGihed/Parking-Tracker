using System.Globalization;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Resolves the <c>at</c> of a time-filtered query: the moment asked for, or now, written with the Brussels offset. The
///              shared <c>InForce</c> filters compare roadworks by the local date of the moment they are given, so a UTC value
///              would pick another day around midnight (ADR-0034).
/// </summary>
public static class BrusselsMoment
{
	#region Public Methods
	/// <summary>
	/// Gives the moment a query is evaluated at, in Brussels time.
	/// </summary>
	/// <param name="requested">The moment the caller asked for, or <see langword="null"/> for now.</param>
	/// <param name="clock">The clock that gives now.</param>
	/// <returns>The same instant with the offset of Brussels at that instant.</returns>
	public static DateTimeOffset Resolve(DateTimeOffset? requested, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(clock);
		return TimeZoneInfo.ConvertTime(requested ?? clock.GetUtcNow(), BrusselsTime.Zone);
	}

	/// <summary>
	/// Reads the <c>at</c> of a query: an ISO 8601 moment, read as UTC when it carries no offset.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/> for none.</param>
	/// <param name="moment">The moment; <see langword="null"/> when the text is <see langword="null"/> or refused.</param>
	/// <returns><see langword="true"/> when the text is <see langword="null"/> or a moment.</returns>
	public static bool TryParse(string? text, out DateTimeOffset? moment)
	{
		moment = null;
		if (text is null)
		{
			return true;
		}

		if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
		{
			return false;
		}

		moment = parsed;
		return true;
	}

	/// <summary>
	/// Writes the moment part of an entity tag: the exact UTC ticks of a moment the caller named, or the minute of the clock when it
	/// asked for now.
	/// </summary>
	/// <param name="requested">The moment the caller asked for, or <see langword="null"/> for now.</param>
	/// <param name="resolved">The moment the query was evaluated at.</param>
	/// <returns>The text.</returns>
	public static string ToTagText(DateTimeOffset? requested, DateTimeOffset resolved)
	{
		return requested is { } named ? "ticks" + named.UtcTicks.ToString(CultureInfo.InvariantCulture) : ToMinuteText(resolved);
	}

	/// <summary>
	/// Writes a moment to the minute, in UTC: the part of an entity tag that follows the clock, so the tag changes with the minute and
	/// not with every request.
	/// </summary>
	/// <param name="moment">The moment.</param>
	/// <returns>The moment as <c>yyyyMMddHHmm</c>.</returns>
	public static string ToMinuteText(DateTimeOffset moment)
	{
		return moment.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
	}
	#endregion
}
