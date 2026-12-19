namespace ParkingTracker.Application.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The numbers of ADR-0045 section 2 that the phone applies, in one place.
/// </summary>
public static class AvailabilityRules
{
	#region Constants
	/// <summary>
	/// The version of the privacy notice that explains the sharing: its date. The server stores it with the consent. The privacy notice
	/// page carries the same date.
	/// </summary>
	public const string NoticeVersion = "2026-12-19";

	/// <summary>
	/// The largest accuracy of a fix, in metres, that may start an event.
	/// </summary>
	public const double MaximumAccuracyMetres = 20;

	/// <summary>
	/// The shortest wait, in seconds, before an event is sent, so that it does not arrive with the write of the parking session.
	/// </summary>
	public const int MinimumDelaySeconds = 30;

	/// <summary>
	/// The longest wait, in seconds, before an event is sent.
	/// </summary>
	public const int MaximumDelaySeconds = 180;

	/// <summary>
	/// The seconds between two tries to send an event that did not leave the phone.
	/// </summary>
	public const int RetrySeconds = 30;

	/// <summary>
	/// The distance, in degrees, that the box read to find a segment must reach beyond the cell of the place, so that a place at the edge of its
	/// cell still finds the surface it stands on. It is at least <see cref="LookupDelta"/>.
	/// </summary>
	public const double LookupMargin = 0.001;

	/// <summary>
	/// The size of the cell, in degrees of latitude (about 550 m), of the fixed grid that a segment lookup reads. Every place of a cell asks for
	/// the same box, so the request does not tell the server where in the cell the driver is.
	/// </summary>
	public const double LookupCellLatitude = 0.005;

	/// <summary>
	/// The size of the cell, in degrees of longitude (about 560 m in Brussels), of the fixed grid that a segment lookup reads.
	/// </summary>
	public const double LookupCellLongitude = 0.008;

	/// <summary>
	/// The distance, in degrees, that a lookup box reaches around a place; it is the smallest margin that <see cref="LookupMargin"/> may have.
	/// </summary>
	public const double LookupDelta = 0.0005;
	#endregion

	#region Static Instances
	/// <summary>
	/// The time that loading the client configuration may take in a run that no screen started, before the event is not sent.
	/// </summary>
	public static readonly TimeSpan ConfigurationLoadLimit = TimeSpan.FromSeconds(10);

	/// <summary>
	/// The lifetime of an answer that gives none, and the wait before a failed read is tried again: the 60 seconds the server states with <c>max-age</c>.
	/// </summary>
	public static readonly TimeSpan DefaultLifetime = TimeSpan.FromSeconds(60);

	/// <summary>
	/// How long an event is kept in memory before it is dropped: a stale event would mislead more than a missing one.
	/// </summary>
	public static readonly TimeSpan HoldLimit = TimeSpan.FromMinutes(10);

	/// <summary>
	/// How young the fix of a car saved by hand must be.
	/// </summary>
	public static readonly TimeSpan FreshFixLimit = TimeSpan.FromMinutes(2);
	#endregion
}
