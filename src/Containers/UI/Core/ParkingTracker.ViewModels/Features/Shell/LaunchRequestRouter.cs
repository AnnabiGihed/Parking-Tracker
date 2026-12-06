using ParkingTracker.ViewModels.Features.Car;

namespace ParkingTracker.ViewModels.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Carries out what the phone asked of the app at launch (<see cref="ILaunchRequests"/>): the "Start timer" action of the
///              parking alert opens the Car tab with the timer sheet open. It takes a request that came before the screen was ready when it
///              starts, and the ones that come while the screen is shown through the event of the port.
/// </summary>
public sealed class LaunchRequestRouter : IDisposable
{
	#region Fields
	/// <summary>
	/// The port to what the phone asked.
	/// </summary>
	private readonly ILaunchRequests requests;

	/// <summary>
	/// The tab shell, which shows the Car tab.
	/// </summary>
	private readonly ShellViewModel tabs;

	/// <summary>
	/// The parked car, whose timer sheet opens.
	/// </summary>
	private readonly CarViewModel car;

	/// <summary>
	/// Whether the router listens to the port.
	/// </summary>
	private bool started;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="LaunchRequestRouter"/> class.
	/// </summary>
	/// <param name="requests">The port to what the phone asked.</param>
	/// <param name="tabs">The tab shell, which shows the Car tab.</param>
	/// <param name="car">The parked car, whose timer sheet opens.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public LaunchRequestRouter(ILaunchRequests requests, ShellViewModel tabs, CarViewModel car)
	{
		ArgumentNullException.ThrowIfNull(requests);
		ArgumentNullException.ThrowIfNull(tabs);
		ArgumentNullException.ThrowIfNull(car);
		this.requests = requests;
		this.tabs = tabs;
		this.car = car;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Starts listening and carries out a request that is already pending. Calling it again does nothing.
	/// </summary>
	public void Start()
	{
		if (started)
		{
			return;
		}

		started = true;
		requests.TimerRequested += OnTimerRequested;
		OpenTimerIfRequested();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		if (started)
		{
			requests.TimerRequested -= OnTimerRequested;
			started = false;
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Carries out a request that arrived while the screen is shown.
	/// </summary>
	/// <param name="sender">The port.</param>
	/// <param name="e">Not used.</param>
	private void OnTimerRequested(object? sender, EventArgs e) => OpenTimerIfRequested();

	/// <summary>
	/// Opens the Car tab with the timer sheet when a request is pending.
	/// </summary>
	private void OpenTimerIfRequested()
	{
		if (!requests.TakeTimerRequest())
		{
			return;
		}

		tabs.Select(AppTab.Car);
		car.OpenTimerSheet();
	}
	#endregion
}
