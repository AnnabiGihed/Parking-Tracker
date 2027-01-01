using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Payment;

namespace ParkingTracker.ViewModels.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Carries out what the phone asked of the app at launch (<see cref="ILaunchRequests"/>): the "Start timer" action of the
///              parking alert opens the Car tab with the timer sheet open, "Choose space" opens the choice of the parking space on
///              the map, and a tap on the home screen widget opens the Car tab. It takes a request that came before the screen was ready when it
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
	/// The choice of the parking space.
	/// </summary>
	private readonly SpaceChoiceViewModel spaceChoice;

	/// <summary>
	/// The offer of the timer after a payment, which makes room for the timer sheet.
	/// </summary>
	private readonly TimerOfferViewModel timerOffer;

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
	/// <param name="spaceChoice">The choice of the parking space.</param>
	/// <param name="timerOffer">The offer of the timer after a payment.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public LaunchRequestRouter(ILaunchRequests requests, ShellViewModel tabs, CarViewModel car, SpaceChoiceViewModel spaceChoice, TimerOfferViewModel timerOffer)
	{
		ArgumentNullException.ThrowIfNull(requests);
		ArgumentNullException.ThrowIfNull(tabs);
		ArgumentNullException.ThrowIfNull(car);
		ArgumentNullException.ThrowIfNull(spaceChoice);
		ArgumentNullException.ThrowIfNull(timerOffer);
		this.spaceChoice = spaceChoice;
		this.timerOffer = timerOffer;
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
		requests.SpaceChoiceRequested += OnSpaceChoiceRequested;
		requests.CarRequested += OnCarRequested;
		OpenCarIfRequested();
		OpenTimerIfRequested();
		_ = ChooseSpaceIfRequestedAsync();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		if (started)
		{
			requests.TimerRequested -= OnTimerRequested;
			requests.SpaceChoiceRequested -= OnSpaceChoiceRequested;
			requests.CarRequested -= OnCarRequested;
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
	/// Carries out a request for the Car tab that arrived while the screen is shown.
	/// </summary>
	/// <param name="sender">The port.</param>
	/// <param name="e">Not used.</param>
	private void OnCarRequested(object? sender, EventArgs e) => OpenCarIfRequested();

	/// <summary>
	/// Shows the Car tab when a request is pending.
	/// </summary>
	private void OpenCarIfRequested()
	{
		if (!requests.TakeCarRequest())
		{
			return;
		}

		// The bar of the choice would lie over the Car tab.
		spaceChoice.Close();
		tabs.Select(AppTab.Car);
	}

	/// <summary>
	/// Carries out a request for the parking space that arrived while the screen is shown.
	/// </summary>
	/// <param name="sender">The port.</param>
	/// <param name="e">Not used.</param>
	private void OnSpaceChoiceRequested(object? sender, EventArgs e) => _ = ChooseSpaceIfRequestedAsync();

	/// <summary>
	/// Opens the choice of the parking space on the Here tab when a request is pending. The choice reads the saved car itself, so it
	/// does not matter whether the screen read it yet.
	/// </summary>
	/// <returns>A task that completes when the choice opened or the user was told why not.</returns>
	private async Task ChooseSpaceIfRequestedAsync()
	{
		if (requests.TakeSpaceChoiceRequest() && await spaceChoice.StartAsync().ConfigureAwait(false))
		{
			tabs.Select(AppTab.Here);
		}
	}

	/// <summary>
	/// Opens the Car tab with the timer sheet when a request is pending.
	/// </summary>
	private void OpenTimerIfRequested()
	{
		if (!requests.TakeTimerRequest())
		{
			return;
		}

		// The bar of the choice would lie over the Car tab.
		spaceChoice.Close();
		tabs.Select(AppTab.Car);
		timerOffer.Withdraw();
		car.OpenTimerSheet();
	}
	#endregion
}
