using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Geo;

namespace ParkingTracker.Application.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The pure rule that decides when the background service follows the position closely (ADR-0033): while the phone is in a
///              vehicle, for 10 minutes after the last driving evidence, and for 10 minutes after a wake-up by the low-power
///              fallback. A phone that stays in a vehicle for 30 minutes with no driving evidence at all stops being followed, so that
///              a missed "left the vehicle" transition cannot keep the GPS on. It also tells when two low-power fixes show movement.
///              It has no clock; the caller passes the time.
/// </summary>
public static class ParkingModeRule
{
	#region Constants
	/// <summary>
	/// The distance in metres between two low-power fixes, after the accuracy of both is taken off, from which the phone counts as
	/// moving.
	/// </summary>
	public const double WakeUpDistanceMetres = 250;
	#endregion

	#region Static Instances
	/// <summary>
	/// How long after the last driving evidence, or after a wake-up, the position is still followed closely.
	/// </summary>
	public static readonly TimeSpan LingerAfterDriving = TimeSpan.FromMinutes(10);

	/// <summary>
	/// How long a phone stays in the "in a vehicle" state without any driving evidence before the position is no longer followed.
	/// </summary>
	public static readonly TimeSpan StuckInVehicleLimit = TimeSpan.FromMinutes(30);

	/// <summary>
	/// The time within which two low-power fixes must show the movement that wakes the service.
	/// </summary>
	public static readonly TimeSpan WakeUpWindow = TimeSpan.FromMinutes(3);
	#endregion

	#region Public Methods
	/// <summary>
	/// Decides how closely the position is followed.
	/// </summary>
	/// <param name="isInVehicle">Whether an in-vehicle transition was entered and not left since.</param>
	/// <param name="lastDrivingEvidence">The last driving fix or in-vehicle transition, or <see langword="null"/> when there is none.</param>
	/// <param name="activeSince">When a low-power wake-up started the close following, or <see langword="null"/> when none did.</param>
	/// <param name="now">The current time.</param>
	/// <returns><see cref="ParkingTrackingMode.Active"/> while a car trip is likely or going on, otherwise <see cref="ParkingTrackingMode.Idle"/>.</returns>
	public static ParkingTrackingMode Decide(bool isInVehicle, DateTimeOffset? lastDrivingEvidence, DateTimeOffset? activeSince, DateTimeOffset now)
	{
		if (isInVehicle && lastDrivingEvidence is { } evidence && now - evidence < StuckInVehicleLimit)
		{
			return ParkingTrackingMode.Active;
		}

		var latest = Latest(lastDrivingEvidence, activeSince);
		return latest is { } moment && now - moment < LingerAfterDriving ? ParkingTrackingMode.Active : ParkingTrackingMode.Idle;
	}

	/// <summary>
	/// Tells whether the newest low-power fix shows movement against any of the fixes of the last three minutes: at driving speed
	/// consecutive low-power fixes are only about 100 m apart, so only the oldest of the window can show 250 m.
	/// </summary>
	/// <param name="recent">The earlier low-power fixes, oldest first.</param>
	/// <param name="latest">The newest fix.</param>
	/// <returns><see langword="true"/> when one of the earlier fixes and the newest show movement.</returns>
	public static bool IsWakeUpMovement(IEnumerable<GpsFix> recent, GpsFix latest)
	{
		ArgumentNullException.ThrowIfNull(recent);
		return recent.Any(earlier => IsWakeUpMovement(earlier, latest));
	}

	/// <summary>
	/// Tells whether two low-power fixes show that the phone moved, so that a cell-tower jump does not count.
	/// </summary>
	/// <param name="earlier">The older fix.</param>
	/// <param name="later">The newer fix.</param>
	/// <returns><see langword="true"/> when the fixes are at most 3 minutes apart and their distance minus both accuracies is 250 m or more.</returns>
	public static bool IsWakeUpMovement(GpsFix earlier, GpsFix later)
	{
		ArgumentNullException.ThrowIfNull(earlier);
		ArgumentNullException.ThrowIfNull(later);
		var elapsed = later.Time - earlier.Time;
		if (elapsed <= TimeSpan.Zero || elapsed > WakeUpWindow)
		{
			return false;
		}

		return GeoMath.Distance(earlier.Point, later.Point) - earlier.AccuracyMetres - later.AccuracyMetres >= WakeUpDistanceMetres;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gives the later of two moments that may be missing.
	/// </summary>
	/// <param name="first">The first moment, or <see langword="null"/>.</param>
	/// <param name="second">The second moment, or <see langword="null"/>.</param>
	/// <returns>The later moment, or <see langword="null"/> when both are missing.</returns>
	private static DateTimeOffset? Latest(DateTimeOffset? first, DateTimeOffset? second)
	{
		if (first is null || second is null)
		{
			return first ?? second;
		}

		return first > second ? first : second;
	}
	#endregion
}
