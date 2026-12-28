using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ILaunchRequests"/> of the phone: <c>MainActivity</c> records here that the "Start timer" or "Choose
///              space" action of the parking alert, or a tap on the home screen widget, opened the app, and the screen takes the request when it is ready. A flag is kept
///              until it is taken, so a start that goes through the sign-in or the first-run flow first still carries it out.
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

	/// <summary>
	/// Whether a request to choose the parking space waits to be taken; read and written like <see cref="timerPending"/>.
	/// </summary>
	private int spaceChoicePending;

	/// <summary>
	/// Whether a request to show the Car tab waits to be taken; read and written like <see cref="timerPending"/>.
	/// </summary>
	private int carPending;
	#endregion

	#region Events
	/// <inheritdoc />
	public event EventHandler? TimerRequested;

	/// <inheritdoc />
	public event EventHandler? SpaceChoiceRequested;

	/// <inheritdoc />
	public event EventHandler? CarRequested;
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

	/// <summary>
	/// Records a request to choose the parking space and tells the screen, when it is shown.
	/// </summary>
	public void RequestSpaceChoice()
	{
		Interlocked.Exchange(ref spaceChoicePending, 1);
		SpaceChoiceRequested?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Records a request to show the Car tab and tells the screen, when it is shown.
	/// </summary>
	public void RequestCar()
	{
		Interlocked.Exchange(ref carPending, 1);
		CarRequested?.Invoke(this, EventArgs.Empty);
	}

	/// <inheritdoc />
	public bool TakeCarRequest() => Interlocked.Exchange(ref carPending, 0) == 1;

	/// <inheritdoc />
	public bool TakeSpaceChoiceRequest() => Interlocked.Exchange(ref spaceChoicePending, 0) == 1;

	/// <inheritdoc />
	public bool TakeTimerRequest() => Interlocked.Exchange(ref timerPending, 0) == 1;
	#endregion
}
