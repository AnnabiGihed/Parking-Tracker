using ParkingTracker.Backend.Application.Features.Availability.Commands.Publish;
using ParkingTracker.Domain.Features.Availability.Services;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Publishes spot availability once at start-up and then at every 10-minute boundary (ADR-0045 section 3), by sending
///              <see cref="PublishAvailabilityCommand"/>. A failed run is logged and the loop goes on to the next boundary; the state held in
///              memory stops being served at its own boundary, so a failure never leaves a stale state. It runs in the one API instance.
///              Its log lines hold no segment, area, count or account.
/// </summary>
public sealed partial class AvailabilityPublisherService : BackgroundService
{
	#region Fields
	/// <summary>
	/// Creates the scope of a run, because the handler uses scoped stores.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;

	/// <summary>
	/// The clock that decides when the next boundary is.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<AvailabilityPublisherService> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityPublisherService"/> class.
	/// </summary>
	/// <param name="scopeFactory">Creates the scope of a run.</param>
	/// <param name="clock">The clock that decides when the next boundary is.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AvailabilityPublisherService(IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<AvailabilityPublisherService> logger)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.scopeFactory = scopeFactory;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		await PublishOnceAsync(stoppingToken).ConfigureAwait(false);
		while (!stoppingToken.IsCancellationRequested)
		{
			var now = clock.GetUtcNow();
			await Task.Delay(AvailabilityBuckets.NextBoundaryAfter(now) - now, clock, stoppingToken).ConfigureAwait(false);
			await PublishOnceAsync(stoppingToken).ConfigureAwait(false);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sends the command in a scope of its own and logs a failure without ending the loop.
	/// </summary>
	/// <param name="cancellationToken">Cancels the run when the host stops.</param>
	/// <returns>A task that completes when the run is over.</returns>
	private async Task PublishOnceAsync(CancellationToken cancellationToken)
	{
		try
		{
			var scope = scopeFactory.CreateAsyncScope();
			await using (scope.ConfigureAwait(false))
			{
				var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new PublishAvailabilityCommand(), cancellationToken).ConfigureAwait(false);
				if (result.IsFailure)
				{
					LogRefused(result.Error.Code);
				}
			}
		}
#pragma warning disable CA1031 // The outermost frame of a background loop: one failed run must not end the service, the next boundary is the retry.
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
		{
			LogFailed(exception);
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a run that the command refused.
	/// </summary>
	/// <param name="code">The error code.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Publishing spot availability was refused: {Code}")]
	private partial void LogRefused(string code);

	/// <summary>
	/// Logs a run that failed; the state in memory stops being served at its own boundary.
	/// </summary>
	/// <param name="exception">The failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Publishing spot availability failed; the next boundary tries again")]
	private partial void LogFailed(Exception exception);
	#endregion
}
