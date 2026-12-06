using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ILaunchRequests"/> of the phone: <c>MainActivity</c> records here that the "Start timer" action of the
///              parking alert opened the app, and the screen takes the request when it is ready. The flag is kept until it is taken, so
///              a start that goes through the sign-in or the first-run flow first still ends on the timer.
/// </summary>
/// <remarks>
/// It holds no Android type, but its only caller is the activity, which cannot be unit-tested on a PC; the router that consumes it is.
/// </remarks>
public sealed class LaunchRequests : ILaunchRequests
{
	#region Fields
	/// <summary>
	/// Whether a request to open the timer waits to be taken; it is read and written from the activity and the UI thread.
	/// </summary>
	private int timerPending;
	#endregion

	#region Events
	/// <inheritdoc />
	public event EventHandler? TimerRequested;
	#endregion

	#region Public Methods
	/// <summary>
	/// Records a request to open the timer and tells the screen, when it is shown.
	/// </summary>
	public void RequestTimer()
	{
		Interlocked.Exchange(ref timerPending, 1);
		TimerRequested?.Invoke(this, EventArgs.Empty);
	}

	/// <inheritdoc />
	public bool TakeTimerRequest() => Interlocked.Exchange(ref timerPending, 0) == 1;
	#endregion
}
