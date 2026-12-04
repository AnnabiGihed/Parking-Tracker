using Microsoft.Extensions.Options;

namespace ParkingTracker.ShadowCompare.Features.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The hosted service that runs the comparison on its schedule: wait until the next run time, run, and ping the dead-man check
///              only when the run succeeded. A failed run is logged and the next one is awaited; the host never stops for it. Time comes from
///              <see cref="TimeProvider"/>, so tests move it.
/// </summary>
public sealed partial class ShadowScheduler : BackgroundService
{
	#region Fields
	/// <summary>
	/// Runs the comparison.
	/// </summary>
	private readonly IShadowRunner runner;

	/// <summary>
	/// Sends the dead-man ping.
	/// </summary>
	private readonly IShadowPing ping;

	/// <summary>
	/// The settings.
	/// </summary>
	private readonly IOptions<ShadowOptions> options;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<ShadowScheduler> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ShadowScheduler"/> class.
	/// </summary>
	/// <param name="runner">Runs the comparison.</param>
	/// <param name="ping">Sends the dead-man ping.</param>
	/// <param name="options">The settings.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ShadowScheduler(IShadowRunner runner, IShadowPing ping, IOptions<ShadowOptions> options, TimeProvider clock, ILogger<ShadowScheduler> logger)
	{
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(ping);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.runner = runner;
		this.ping = ping;
		this.options = options;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		var settings = options.Value;
		var zone = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
		if (settings.RunOnStart)
		{
			await RunOnceAsync(stoppingToken).ConfigureAwait(false);
		}

		while (!stoppingToken.IsCancellationRequested)
		{
			var next = ShadowSchedule.NextRun(clock.GetUtcNow(), settings, zone);
			try
			{
				await Task.Delay(TimeSpan.FromTicks(Math.Max(0, (next - clock.GetUtcNow()).Ticks)), clock, stoppingToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}

			await RunOnceAsync(stoppingToken).ConfigureAwait(false);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs the comparison once and pings when it succeeded.
	/// </summary>
	/// <param name="cancellationToken">Cancels the run.</param>
	/// <returns>A task that completes when the run and its ping ended.</returns>
	private async Task RunOnceAsync(CancellationToken cancellationToken)
	{
		try
		{
			var stored = await runner.RunAsync(clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
			LogRan(stored);
			await ping.PingAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// The host is stopping: not a failed run.
		}
#pragma warning disable CA1031 // A failed run must not stop the host; it is logged and the next one is awaited.
		catch (Exception exception)
#pragma warning restore CA1031
		{
			LogFailed(exception);
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a run that stored its comparisons.
	/// </summary>
	/// <param name="stored">The number of comparisons stored.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Shadow run stored {Stored} comparisons")]
	private partial void LogRan(int stored);

	/// <summary>
	/// Logs a run that failed.
	/// </summary>
	/// <param name="exception">The failure.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Shadow run failed")]
	private partial void LogFailed(Exception exception);
	#endregion
}
