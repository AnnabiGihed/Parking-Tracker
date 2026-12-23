using Microsoft.Extensions.Options;
using ParkingTracker.Backend.Application.Features.Administration.Queries.AreAllMunicipalRunsSucceeded;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.PublishDataset;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.AbandonRefreshRun;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.FinishRefreshRun;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.StartRefreshRun;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.RefreshJobs.Features.DeadMan;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Runs one refresh plan (architecture 5.6): starts the run, publishes each source in its own scope and command, goes on
///              after a source that failed, always finishes the run, then logs one line and pings the dead-man check after a run that
///              succeeded; the run of a municipality that completes the set of the daily municipal runs of its date also pings the
///              shared check of the municipalities. Cancellation, which is a shutdown, is the one exception: the run stays running, the next start of the host
///              marks it abandoned, and Hangfire runs the job again. A source that throws leaves no step and so fails the run with
///              <c>Refresh.SourceMissing</c>; the cause goes to the log.
/// </summary>
public sealed class RefreshPipeline
{
	#region Constants
	/// <summary>
	/// The number of bytes in a MiB.
	/// </summary>
	private const long MiB = 1024 * 1024;
	#endregion

	#region Static Instances
	/// <summary>
	/// The failure of a run that could not be finished.
	/// </summary>
	private static readonly Error FinishFailed = new("Refresh.FinishFailed", "The refresh run could not be finished.");
	#endregion

	#region Fields
	/// <summary>
	/// Opens one scope per command.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;

	/// <summary>
	/// Builds the download of a source.
	/// </summary>
	private readonly SourceDownloads downloads;

	/// <summary>
	/// Takes the next step after a run that used a delivery of the City documents.
	/// </summary>
	private readonly CityDeliveries deliveries;

	/// <summary>
	/// Sends the dead-man ping.
	/// </summary>
	private readonly DeadManPinger pinger;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// How long a run may stay running before the next start of its job abandons it.
	/// </summary>
	private readonly TimeSpan stuckRunAfter;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<RefreshPipeline> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshPipeline"/> class.
	/// </summary>
	/// <param name="scopeFactory">Opens one scope per command.</param>
	/// <param name="downloads">Builds the download of a source.</param>
	/// <param name="deliveries">Takes the next step after a run that used a delivery of the City documents.</param>
	/// <param name="pinger">Sends the dead-man ping.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="options">The settings of the host.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public RefreshPipeline(IServiceScopeFactory scopeFactory, SourceDownloads downloads, CityDeliveries deliveries, DeadManPinger pinger, TimeProvider clock, IOptions<RefreshJobsOptions> options, ILogger<RefreshPipeline> logger)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		ArgumentNullException.ThrowIfNull(downloads);
		ArgumentNullException.ThrowIfNull(deliveries);
		ArgumentNullException.ThrowIfNull(pinger);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(logger);
		this.scopeFactory = scopeFactory;
		this.downloads = downloads;
		this.deliveries = deliveries;
		this.pinger = pinger;
		this.clock = clock;
		stuckRunAfter = options.Value.StuckRunAfter;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Runs a plan once.
	/// </summary>
	/// <param name="plan">The plan.</param>
	/// <param name="trigger">What starts the run; <see cref="RunTrigger.Retry"/> when <paramref name="retryOf"/> is set.</param>
	/// <param name="retryOf">The run this one retries, or <see langword="null"/>.</param>
	/// <param name="started">Called with the identifier of the run as soon as it started.</param>
	/// <param name="cancellationToken">Cancels the run, which leaves it running.</param>
	/// <returns>How the run ended, or the failure to start it.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public async Task<Result<FinishedRun>> RunAsync(RefreshPlan plan, RunTrigger trigger, Guid? retryOf, Action<Guid> started, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(plan);
		ArgumentNullException.ThrowIfNull(started);
		var begin = clock.GetUtcNow();
		var scheduledForDate = BrusselsToday();
		var start = await SendAsync(new StartRefreshRunCommand(plan.AreaCode, plan.Job, trigger, scheduledForDate, retryOf, stuckRunAfter), cancellationToken).ConfigureAwait(false);
		if (start.IsFailure)
		{
			return Result.Failure<FinishedRun>(start.Error, start.ResultExceptionType);
		}

		var runId = start.Value.RunId;
		DateTimeOffset? deliveredAt = null;
		try
		{
			started(runId);
			foreach (var source in start.Value.RequiredSources)
			{
				deliveredAt = await PublishAsync(runId, plan, source, cancellationToken).ConfigureAwait(false) ?? deliveredAt;
			}
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			RefreshRunLog.RunNotFinished(logger, exception, runId, "a step threw before the run was finished"); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		var finish = await FinishAsync(runId, cancellationToken).ConfigureAwait(false);
		if (finish.IsFailure)
		{
			return finish;
		}

		Log(plan, finish.Value, clock.GetUtcNow() - begin);
		if (finish.Value.Status == RunStatus.Succeeded)
		{
			if (deliveredAt is { } moment)
			{
				await deliveries.ContinueAsync(plan, runId, moment, cancellationToken).ConfigureAwait(false);
			}

			await pinger.PingAsync(plan.DeadManKey, cancellationToken).ConfigureAwait(false);
			if (IsMunicipalDaily(plan))
			{
				await PingMunicipalitiesWhenCompleteAsync(scheduledForDate, cancellationToken).ConfigureAwait(false);
			}
		}

		return finish;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a plan is the daily refresh of a municipality, the runs the shared check of the municipalities waits for.
	/// </summary>
	/// <param name="plan">The plan.</param>
	/// <returns><see langword="true"/> for a daily plan of an area that is not the region.</returns>
	private static bool IsMunicipalDaily(RefreshPlan plan)
	{
		return plan.Job == RefreshJob.Daily && !string.Equals(plan.AreaCode, AreaCode.RegionValue, StringComparison.Ordinal);
	}

	/// <summary>
	/// Pings the shared check of the municipalities when every municipality has a succeeded daily run for the date, that is, when
	/// the run that just ended completed the set. A failure of the check is logged and never changes the run.
	/// </summary>
	/// <param name="scheduledForDate">The date the run refreshed the data for.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>A task that completes when the check and the ping were done or skipped.</returns>
	private async Task PingMunicipalitiesWhenCompleteAsync(DateOnly scheduledForDate, CancellationToken cancellationToken)
	{
		try
		{
			var scope = scopeFactory.CreateAsyncScope();
			await using (scope.ConfigureAwait(false))
			{
				var complete = await scope.ServiceProvider.GetRequiredService<ISender>()
					.Send(new AreAllMunicipalRunsSucceededQuery(scheduledForDate), cancellationToken)
					.ConfigureAwait(false);
				if (complete.IsFailure)
				{
					RefreshRunLog.MunicipalSetNotChecked(logger, null, complete.Error.Code);
					return;
				}

				if (!complete.Value)
				{
					return;
				}
			}

			await pinger.PingAsync(nameof(DeadManOptions.Municipalities), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			RefreshRunLog.MunicipalSetNotChecked(logger, exception, exception.GetType().Name);
		}
	}

	/// <summary>
	/// Finishes the run. When the finish fails or throws, the run is abandoned so that it does not stay running and block its job;
	/// the failure is returned either way. Cancellation passes through, because a shutdown leaves the run to the next start.
	/// </summary>
	/// <param name="runId">The run.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>A task with the finished run, or the failure.</returns>
	private async Task<Result<FinishedRun>> FinishAsync(Guid runId, CancellationToken cancellationToken)
	{
		Result<FinishedRun> finish;
		try
		{
			finish = await SendAsync(new FinishRefreshRunCommand(runId), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			RefreshRunLog.RunNotFinished(logger, exception, runId, exception.GetType().Name);
			finish = Result.Failure<FinishedRun>(FinishFailed);
		}

		if (finish.IsFailure)
		{
			await AbandonAsync(runId, cancellationToken).ConfigureAwait(false);
		}

		return finish;
	}

	/// <summary>
	/// Marks the run abandoned, and logs when even that fails.
	/// </summary>
	/// <param name="runId">The run.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>A task that completes when the attempt has ended.</returns>
	private async Task AbandonAsync(Guid runId, CancellationToken cancellationToken)
	{
		try
		{
			var abandoned = await SendAsync(new AbandonRefreshRunCommand(runId), cancellationToken).ConfigureAwait(false);
			if (abandoned.IsFailure)
			{
				RefreshRunLog.RunNotAbandoned(logger, null, runId, abandoned.Error.Code);
			}
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			RefreshRunLog.RunNotAbandoned(logger, exception, runId, exception.GetType().Name);
		}
	}

	/// <summary>
	/// Publishes one source; a failure or an exception is logged, not thrown, so the other sources still run.
	/// </summary>
	/// <param name="runId">The identifier of the run.</param>
	/// <param name="plan">The plan.</param>
	/// <param name="source">The source.</param>
	/// <param name="cancellationToken">Cancels the publication.</param>
	/// <returns>A task, when the source was tried, with the moment of the delivery of City documents it read, or <see langword="null"/>.</returns>
	private async Task<DateTimeOffset?> PublishAsync(Guid runId, RefreshPlan plan, SourceKind source, CancellationToken cancellationToken)
	{
		try
		{
			var download = await downloads.CreateAsync(plan.AreaCode, source, cancellationToken).ConfigureAwait(false);
			var result = await SendAsync(new PublishDatasetCommand(runId, plan.AreaCode, download), cancellationToken).ConfigureAwait(false);
			if (result.IsFailure)
			{
				RefreshRunLog.SourceNotPublished(logger, null, source, result.Error.Code);
			}

			return (download as ICityDocumentDownload)?.DeliveredAtUtc;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			RefreshRunLog.SourceNotPublished(logger, exception, source, exception.GetType().Name);
			return null;
		}
	}

	/// <summary>
	/// Sends one command in a scope of its own, as the start-up work does, so a failed save never leaks into the next command.
	/// </summary>
	/// <typeparam name="TResponse">The type the command answers.</typeparam>
	/// <param name="command">The command.</param>
	/// <param name="cancellationToken">Cancels the command.</param>
	/// <returns>The result of the command.</returns>
	private async Task<Result<TResponse>> SendAsync<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			return await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Gets today's date in Brussels, the date a run refreshes the data for.
	/// </summary>
	/// <returns>The date.</returns>
	private DateOnly BrusselsToday()
	{
		var brussels = TimeZoneInfo.FindSystemTimeZoneById(RefreshSchedule.TimeZoneId);
		return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), brussels).DateTime);
	}

	/// <summary>
	/// Writes the line of a finished run.
	/// </summary>
	/// <param name="plan">The plan.</param>
	/// <param name="finished">How the run ended.</param>
	/// <param name="duration">How long the run took.</param>
	private void Log(RefreshPlan plan, FinishedRun finished, TimeSpan duration)
	{
		if (!logger.IsEnabled(LogLevel.Information))
		{
			return;
		}

		var codes = finished.StepFailures.Select(code => code.Value).ToList();
		if (finished.FailureCode is not null && !codes.Contains(finished.FailureCode.Value, StringComparer.Ordinal))
		{
			codes.Add(finished.FailureCode.Value);
		}

		var rows = string.Join(',', finished.Rows.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}"));
		var codeText = codes.Count == 0 ? "none" : string.Join(',', codes); // not-user-text: diagnostic of the jobs host, logged and never shown
		var peakMiB = MemoryProbe.PeakBytes() / MiB;
		RefreshRunLog.RunFinished(logger, plan.AreaCode, plan.Job, finished.Attempt, finished.Status, codeText, (long)duration.TotalMilliseconds, rows, peakMiB);
	}
	#endregion
}
