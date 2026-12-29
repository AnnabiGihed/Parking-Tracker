using System.Globalization;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Cars.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;

namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ICarWidgetUpdater"/> of the app. Every request has a number; one reading runs at a time, and an answer is
///              shown only when no later request came while it was read, otherwise it is read again. A sign-out is shown at once and takes
///              a number too, so that a drawing in progress never puts the car of the account that left back on screen.
/// </summary>
public sealed partial class CarWidgetUpdater : ICarWidgetUpdater, IDisposable
{
	#region Fields
	/// <summary>
	/// The widgets of the host.
	/// </summary>
	private readonly IParkedCarWidget widget;

	/// <summary>
	/// Reads what the widgets have to say.
	/// </summary>
	private readonly ICarWidgetReader reader;

	/// <summary>
	/// The tokens, whose saving and deletion are the sign-in and the sign-out.
	/// </summary>
	private readonly ISessionTokenStore sessions;

	/// <summary>
	/// The planner of the alerts, which changes its plan when the car is saved, moved or cleared, also in the background.
	/// </summary>
	private readonly IMoveCarAlertPlanner planner;

	/// <summary>
	/// Clock that tells which day a time is.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<CarWidgetUpdater> logger;

	/// <summary>
	/// Guards the fields below and every drawing.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The number of the latest request.
	/// </summary>
	private long latest;

	/// <summary>
	/// The language of the latest request.
	/// </summary>
	private CultureInfo culture = CultureInfo.CurrentUICulture;

	/// <summary>
	/// The drawing in progress, or <see langword="null"/> when none runs.
	/// </summary>
	private TaskCompletionSource? drawing;

	/// <summary>
	/// The state on screen, or <see langword="null"/> when nothing was drawn since the app started.
	/// </summary>
	private CarWidgetState? shown;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarWidgetUpdater"/> class, which starts to follow the session and the plan.
	/// </summary>
	/// <param name="widget">The widgets of the host.</param>
	/// <param name="reader">Reads what the widgets have to say.</param>
	/// <param name="sessions">The tokens of the session.</param>
	/// <param name="planner">The planner of the alerts.</param>
	/// <param name="clock">Clock that tells the current moment.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CarWidgetUpdater(IParkedCarWidget widget, ICarWidgetReader reader, ISessionTokenStore sessions, IMoveCarAlertPlanner planner, TimeProvider clock, ILogger<CarWidgetUpdater> logger)
	{
		ArgumentNullException.ThrowIfNull(widget);
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(planner);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.widget = widget;
		this.reader = reader;
		this.sessions = sessions;
		this.planner = planner;
		this.clock = clock;
		this.logger = logger;
		sessions.SessionChanged += OnSessionChanged;
		planner.Changed += OnPlanChanged;
	}
	#endregion

	#region ICarWidgetUpdater Implementation
	/// <inheritdoc />
	public Task RefreshAsync(CancellationToken cancellationToken = default)
	{
		TaskCompletionSource current;
		var starts = false;
		lock (gate)
		{
			latest++;
			culture = CultureInfo.CurrentUICulture;
			if (drawing is null)
			{
				drawing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				starts = true;
			}

			current = drawing;
		}

		if (starts)
		{
			_ = DrawAsync(current);
		}

		return current.Task.WaitAsync(cancellationToken);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		sessions.SessionChanged -= OnSessionChanged;
		planner.Changed -= OnPlanChanged;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads and draws until the answer on screen is the one to the latest request.
	/// </summary>
	/// <param name="done">Completed at the end, for everybody who waits.</param>
	/// <returns>A task that completes at the end.</returns>
	private async Task DrawAsync(TaskCompletionSource done)
	{
		try
		{
			while (true)
			{
				long number;
				lock (gate)
				{
					number = latest;
				}

				try
				{
					var content = widget.IsPlaced ? await reader.ReadAsync().ConfigureAwait(false) : null;
					lock (gate)
					{
						if (number != latest)
						{
							continue;
						}

						if (content is not null)
						{
							Show(content, culture);
						}

						drawing = null;
						return;
					}
				}
				catch (Exception exception)
				{
					// The widget must never break the screen, a receiver or the service.
					LogDrawFailed(logger, exception.GetType().Name);
					lock (gate)
					{
						// A request that came while this one was read is still owed its drawing.
						if (number == latest)
						{
							drawing = null;
							return;
						}
					}
				}
			}
		}
		finally
		{
			done.TrySetResult();
		}
	}

	/// <summary>
	/// Draws a content; the caller holds <see cref="gate"/>.
	/// </summary>
	/// <param name="content">The content.</param>
	/// <param name="language">The language to write in.</param>
	private void Show(CarWidgetContent content, CultureInfo language)
	{
		widget.Show(CarWidgetTextFormatter.Format(content, clock.GetUtcNow(), language), content.NextChange);
		shown = content.State;
	}

	/// <summary>
	/// Shows "signed out" at once after the tokens were deleted, and reads again after a sign-in. New tokens of the same session
	/// change nothing on screen.
	/// </summary>
	/// <returns>A task that completes when the widgets follow the session.</returns>
	private async Task FollowSessionAsync()
	{
		try
		{
			if (await sessions.GetAsync().ConfigureAwait(false) is null)
			{
				lock (gate)
				{
					latest++;
					if (widget.IsPlaced)
					{
						Show(new CarWidgetContent(CarWidgetState.SignedOut), CultureInfo.CurrentUICulture);
					}
				}

				return;
			}

			bool needsDrawing;
			lock (gate)
			{
				needsDrawing = shown is null or CarWidgetState.SignedOut;
			}

			if (needsDrawing)
			{
				await RefreshAsync().ConfigureAwait(false);
			}
		}
		catch (Exception exception)
		{
			LogDrawFailed(logger, exception.GetType().Name);
		}
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Follows a sign-in or a sign-out.
	/// </summary>
	/// <param name="sender">The token store.</param>
	/// <param name="e">Nothing.</param>
	private void OnSessionChanged(object? sender, EventArgs e) => _ = FollowSessionAsync();

	/// <summary>
	/// Draws again after the plan of the alerts changed.
	/// </summary>
	/// <param name="sender">The planner.</param>
	/// <param name="e">Nothing.</param>
	private void OnPlanChanged(object? sender, EventArgs e) => _ = RefreshAsync();
	#endregion

	#region Logging
	/// <summary>
	/// Logs that drawing the widget failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="failure">The type of the failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Drawing the parked car widget failed ({Failure})")]
	private static partial void LogDrawFailed(ILogger logger, string failure);
	#endregion
}
