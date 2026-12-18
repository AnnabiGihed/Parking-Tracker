using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;

namespace ParkingTracker.ViewModels.Features.SpotCheck.Tracking;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Decides when a change between covered and not covered is announced with a message and a vibration (ADR-0033). A
///              position that jitters near the edge of a zone flips the answer from one check to the next; the user is told only when
///              the new status is seen in two consecutive checks of the user's own position that are accurate enough, at most once a
///              minute and never while the app is in the background. A change seen in the background is adopted silently, so that no
///              stale news waits for the user's return. It holds no clock: the caller passes the time. It is not thread-safe; the
///              caller holds its own lock.
/// </summary>
public sealed class CoverageAnnouncer
{
	#region Constants
	/// <summary>
	/// How many consecutive accurate checks must show the new status before it is announced.
	/// </summary>
	public const int ConfirmingChecks = 2;
	#endregion

	#region Static Instances
	/// <summary>
	/// The shortest time between two announcements.
	/// </summary>
	public static readonly TimeSpan MinimumGap = TimeSpan.FromSeconds(60);
	#endregion

	#region Fields
	/// <summary>
	/// The status the user was last told, or first saw, or <see langword="null"/> before the first accurate answer.
	/// </summary>
	private SpotStatus? confirmed;

	/// <summary>
	/// The status that differs from <see cref="confirmed"/> and is being confirmed.
	/// </summary>
	private SpotStatus? pending;

	/// <summary>
	/// How many consecutive accurate checks showed <see cref="pending"/>.
	/// </summary>
	private int pendingChecks;

	/// <summary>
	/// When the last announcement was made, or <see langword="null"/> when none was.
	/// </summary>
	private DateTimeOffset? lastAnnounced;
	#endregion

	#region Public Methods
	/// <summary>
	/// Forgets what the user saw, which starts a fresh follow.
	/// </summary>
	public void Reset()
	{
		confirmed = null;
		pending = null;
		pendingChecks = 0;
		lastAnnounced = null;
	}

	/// <summary>
	/// Records the answer of a check of the user's own position.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <param name="accuracyMetres">The accuracy of the position in metres, or <see langword="null"/> when unknown.</param>
	/// <param name="now">The current moment.</param>
	/// <param name="inBackground">Whether the app is off screen.</param>
	/// <returns>The status to announce, or <see langword="null"/> when nothing is announced.</returns>
	public SpotStatus? Observe(SpotStatus status, double? accuracyMetres, DateTimeOffset now, bool inBackground)
	{
		if (status == SpotStatus.Unknown || accuracyMetres is not <= SpotDecider.MaxGpsAccuracyMetres)
		{
			pending = null;
			pendingChecks = 0;
			return null;
		}

		if (confirmed is null || status == confirmed)
		{
			confirmed ??= status;
			pending = null;
			pendingChecks = 0;
			return null;
		}

		pendingChecks = pending == status ? pendingChecks + 1 : 1;
		pending = status;
		if (pendingChecks < ConfirmingChecks)
		{
			return null;
		}

		if (inBackground)
		{
			Adopt(status);
			return null;
		}

		if (lastAnnounced is { } last && now - last < MinimumGap)
		{
			return null;
		}

		Adopt(status);
		lastAnnounced = now;
		return status;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Takes a status as the one the user knows.
	/// </summary>
	/// <param name="status">The status.</param>
	private void Adopt(SpotStatus status)
	{
		confirmed = status;
		pending = null;
		pendingChecks = 0;
	}
	#endregion
}
