using Hangfire.Server;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The shared body of the refresh jobs (architecture 5.6). It reads the Hangfire job parameter <c>RefreshRunId</c>, which
///              the job stored when its run started, so a retry by Hangfire starts the next attempt of that run; it stores the new run
///              id; and it throws <see cref="TransientRefreshFailureException"/> when the run failed on a step a later attempt can fix,
///              which is the only exception Hangfire retries. A retry of a run that a newer run replaced is skipped. Any other failure to
///              start is thrown as an <see cref="InvalidOperationException"/>, which Hangfire does not retry.
/// </summary>
public sealed class RefreshJobRunner
{
	#region Constants
	/// <summary>
	/// The name of the Hangfire job parameter that holds the identifier of the run.
	/// </summary>
	public const string RunIdParameter = "RefreshRunId";

	/// <summary>
	/// The name of the Hangfire job parameter that marks a run an administrator requested; without it a first attempt is scheduled.
	/// </summary>
	public const string ManualParameter = "RefreshManual";
	#endregion

	#region Fields
	/// <summary>
	/// Runs a plan.
	/// </summary>
	private readonly RefreshPipeline pipeline;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<RefreshJobRunner> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshJobRunner"/> class.
	/// </summary>
	/// <param name="pipeline">Runs a plan.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public RefreshJobRunner(RefreshPipeline pipeline, ILogger<RefreshJobRunner> logger)
	{
		ArgumentNullException.ThrowIfNull(pipeline);
		ArgumentNullException.ThrowIfNull(logger);
		this.pipeline = pipeline;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Runs a plan for a job.
	/// </summary>
	/// <param name="plan">The plan.</param>
	/// <param name="context">The context of the Hangfire job, or <see langword="null"/> outside Hangfire.</param>
	/// <param name="cancellationToken">Cancels the run.</param>
	/// <returns>A task that completes when the run ended without a transient failure.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
	/// <exception cref="TransientRefreshFailureException">The run failed on a step that a later attempt can fix.</exception>
	/// <exception cref="InvalidOperationException">The run could not start.</exception>
	public async Task RunAsync(RefreshPlan plan, PerformContext? context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(plan);
		var retryOf = ReadRetryOf(context);
		var trigger = TriggerOf(context, retryOf);
		var result = await pipeline.RunAsync(plan, trigger, retryOf, id => context?.SetJobParameter(RunIdParameter, id.ToString()), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			if (string.Equals(result.Error.Code, PublicationErrors.RetrySuperseded.Code, StringComparison.Ordinal))
			{
				RefreshRunLog.RetrySkipped(logger, plan.AreaCode, plan.Job);
				return;
			}

			throw new InvalidOperationException($"The refresh run of {plan.AreaCode}/{plan.Job} could not start: {result.Error.Code}");
		}

		var transient = result.Value.Status == RunStatus.Failed
			? result.Value.StepFailures.Where(TransientFailures.IsTransient).Select(code => code.Value).ToList()
			: [];
		if (transient.Count > 0)
		{
			throw TransientRefreshFailureException.ForCodes(transient);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Decides what started the run: an earlier attempt makes it a retry, the manual marker a manual run, anything else a scheduled run.
	/// </summary>
	/// <param name="context">The context of the Hangfire job, or <see langword="null"/>.</param>
	/// <param name="retryOf">The run an earlier attempt started, or <see langword="null"/>.</param>
	/// <returns>The trigger.</returns>
	private static RunTrigger TriggerOf(PerformContext? context, Guid? retryOf)
	{
		if (retryOf is not null)
		{
			return RunTrigger.Retry;
		}

		return IsManual(context) ? RunTrigger.Manual : RunTrigger.Scheduled;
	}

	/// <summary>
	/// Tells whether an administrator requested the Hangfire job.
	/// </summary>
	/// <param name="context">The context of the Hangfire job, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the job carries the manual marker.</returns>
	private static bool IsManual(PerformContext? context)
	{
		return string.Equals(context?.GetJobParameter<string>(ManualParameter), bool.TrueString, StringComparison.Ordinal);
	}

	/// <summary>
	/// Reads the run an earlier attempt of this Hangfire job started.
	/// </summary>
	/// <param name="context">The context of the Hangfire job, or <see langword="null"/>.</param>
	/// <returns>The identifier of the run to retry, or <see langword="null"/> for a first attempt.</returns>
	private static Guid? ReadRetryOf(PerformContext? context)
	{
		var text = context?.GetJobParameter<string>(RunIdParameter);
		return Guid.TryParse(text, out var id) ? id : null;
	}
	#endregion
}
