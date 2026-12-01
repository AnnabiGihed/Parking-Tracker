using Android.OS;

namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Converts the elapsed-realtime clock of the phone, which fixes and activity transitions are stamped with, to UTC
///              (ADR-0033). Both use that one base, so a late transition and a fix compare correctly even when the wall clock was
///              set meanwhile.
/// </summary>
internal static class ElapsedClock
{
	#region Public Methods
	/// <summary>
	/// Converts a moment of the elapsed-realtime clock to UTC.
	/// </summary>
	/// <param name="elapsedRealtimeNanos">Nanoseconds since the phone started, as the system reports them.</param>
	/// <returns>The same moment on the wall clock.</returns>
	public static DateTimeOffset ToUtc(long elapsedRealtimeNanos)
	{
		var ageTicks = (SystemClock.ElapsedRealtimeNanos() - elapsedRealtimeNanos) / 100;
		return DateTimeOffset.UtcNow - TimeSpan.FromTicks(ageTicks);
	}
	#endregion
}
