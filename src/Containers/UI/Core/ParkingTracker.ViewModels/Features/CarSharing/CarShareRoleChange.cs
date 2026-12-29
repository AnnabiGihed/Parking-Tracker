using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;

namespace ParkingTracker.ViewModels.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What happens to the phone when sharing gives the account another car (ADR-0058): the reminders of the former car are
///              removed, the screens load the car of now, and its reminders are planned.
/// </summary>
public sealed partial class CarShareRoleChange : IDisposable
{
	#region Fields
	/// <summary>
	/// The side of the shared car.
	/// </summary>
	private readonly ICarShareStore store;

	/// <summary>
	/// The reminder alarms.
	/// </summary>
	private readonly IAlarmScheduler alarms;

	/// <summary>
	/// Plans the alerts before the paid hours.
	/// </summary>
	private readonly IMoveCarAlertPlanner planner;

	/// <summary>
	/// Restores the timer's reminders.
	/// </summary>
	private readonly TimerRestorer timers;

	/// <summary>
	/// The home screen widget.
	/// </summary>
	private readonly ICarWidgetUpdater widget;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<CarShareRoleChange> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShareRoleChange"/> class and starts listening.
	/// </summary>
	/// <param name="store">The side of the shared car.</param>
	/// <param name="alarms">The reminder alarms.</param>
	/// <param name="planner">Plans the alerts before the paid hours.</param>
	/// <param name="timers">Restores the timer's reminders.</param>
	/// <param name="widget">The home screen widget.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CarShareRoleChange(ICarShareStore store, IAlarmScheduler alarms, IMoveCarAlertPlanner planner, TimerRestorer timers, ICarWidgetUpdater widget, ILogger<CarShareRoleChange> logger)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(alarms);
		ArgumentNullException.ThrowIfNull(planner);
		ArgumentNullException.ThrowIfNull(timers);
		ArgumentNullException.ThrowIfNull(widget);
		ArgumentNullException.ThrowIfNull(logger);
		this.store = store;
		this.alarms = alarms;
		this.planner = planner;
		this.timers = timers;
		this.widget = widget;
		this.logger = logger;
		store.RoleChanged += OnRoleChanged;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the side of the shared car.
	/// </summary>
	public ICarShareStore Store => store;

	/// <summary>
	/// Gets how often the car of the account changed, so that an action offered before a change can be refused after it.
	/// </summary>
	public int Count { get; private set; }

	/// <summary>
	/// Gets the work of the last change.
	/// </summary>
	public Task Completion { get; private set; } = Task.CompletedTask;
	#endregion

	#region Events
	/// <summary>
	/// Raised once the reminders of the former car are removed, for the screens to load the car of now.
	/// </summary>
	public event EventHandler? CarReplaced;
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose() => store.RoleChanged -= OnRoleChanged;
	#endregion

	#region Logging
	/// <summary>
	/// Logs that the reminders could not be replaced.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Replacing the reminders after the shared car changed failed")]
	private static partial void LogFailed(ILogger logger, Exception exception);
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the work of a change. The change is found while the parked car is held, so nothing is awaited here.
	/// </summary>
	/// <param name="sender">The sender.</param>
	/// <param name="e">No data.</param>
	private void OnRoleChanged(object? sender, EventArgs e)
	{
		Count++;
		Completion = ReplaceAsync();
	}

	/// <summary>
	/// Removes the reminders of the former car and plans those of the car of now.
	/// </summary>
	/// <returns>A task that completes when done.</returns>
	private async Task ReplaceAsync()
	{
		await Task.Yield();
		try
		{
			await alarms.CancelAsync(ReminderGroup.Timer).ConfigureAwait(false);
			await planner.CancelAsync().ConfigureAwait(false);
			CarReplaced?.Invoke(this, EventArgs.Empty);
			_ = await timers.RestoreAsync().ConfigureAwait(false);
			await planner.RefreshAsync().ConfigureAwait(false);
			await widget.RefreshAsync().ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			LogFailed(logger, exception);
		}
	}
	#endregion
}
