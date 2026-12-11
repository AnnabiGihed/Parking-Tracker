using Microsoft.Extensions.Options;

namespace ParkingTracker.ApiService.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The hosted service that runs <see cref="AccountMaintenanceRunner"/> once after a first wait and then at every interval
///              (ADR-0043). A pass that throws is logged and the next one is awaited; the host never stops for it. Time comes from
///              <see cref="TimeProvider"/>, so tests move it.
/// </summary>
public sealed partial class AccountMaintenanceService : BackgroundService
{
	#region Fields
	/// <summary>
	/// Runs one pass.
	/// </summary>
	private readonly AccountMaintenanceRunner runner;

	/// <summary>
	/// The settings.
	/// </summary>
	private readonly IOptions<AccountMaintenanceOptions> options;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<AccountMaintenanceService> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountMaintenanceService"/> class.
	/// </summary>
	/// <param name="runner">Runs one pass.</param>
	/// <param name="options">The settings.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AccountMaintenanceService(AccountMaintenanceRunner runner, IOptions<AccountMaintenanceOptions> options, TimeProvider clock, ILogger<AccountMaintenanceService> logger)
	{
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.runner = runner;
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
		try
		{
			await Task.Delay(settings.InitialDelay, clock, stoppingToken).ConfigureAwait(false);
			while (!stoppingToken.IsCancellationRequested)
			{
				await RunOnceAsync(stoppingToken).ConfigureAwait(false);
				await Task.Delay(settings.Interval, clock, stoppingToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
		{
			// The host is stopping: the wait ended, not a failure.
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs one pass and logs a failure.
	/// </summary>
	/// <param name="cancellationToken">Cancels the pass.</param>
	/// <returns>A task that completes when the pass ended.</returns>
	private async Task RunOnceAsync(CancellationToken cancellationToken)
	{
		try
		{
			await runner.RunOnceAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
#pragma warning disable CA1031 // A failed pass must not stop the host; it is logged and the next one is awaited.
		catch (Exception exception)
#pragma warning restore CA1031
		{
			LogFailed(exception);
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a pass that failed.
	/// </summary>
	/// <param name="exception">The failure.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Account maintenance pass failed")]
	private partial void LogFailed(Exception exception);
	#endregion
}
