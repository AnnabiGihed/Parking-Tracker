using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The log lines of the refresh pipeline. One line per run carries the area, the job, the attempt, the status, the failure
///              codes, the duration, the rows of each source and the peak memory (<c>memory.peak</c>), which the exit check of the pull
///              request reads with <c>docker compose logs jobs</c>. No line carries an address with a query, a body or a secret.
/// </summary>
public static partial class RefreshRunLog
{
	#region Logging
	/// <summary>
	/// Logs how a run ended.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="area">The code of the area.</param>
	/// <param name="job">The refresh job.</param>
	/// <param name="attempt">The attempt number.</param>
	/// <param name="status">The final status.</param>
	/// <param name="codes">The failure codes, or <c>none</c>.</param>
	/// <param name="durationMs">The duration of the run in milliseconds.</param>
	/// <param name="rows">The rows of each source.</param>
	/// <param name="peakMemoryMiB">The peak memory in MiB.</param>
	[LoggerMessage(EventId = 7001, Level = LogLevel.Information, Message = "Refresh run {Area}/{Job} attempt {Attempt} {Status}: codes={Codes} duration_ms={DurationMs} rows={Rows} memory.peak={PeakMemoryMiB} MiB")]
	public static partial void RunFinished(ILogger logger, string area, RefreshJob job, int attempt, RunStatus status, string codes, long durationMs, string rows, long peakMemoryMiB);

	/// <summary>
	/// Logs a source whose publication threw or failed without a step.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The exception, or <see langword="null"/>.</param>
	/// <param name="source">The source.</param>
	/// <param name="reason">The reason, a failure code or a short text.</param>
	[LoggerMessage(EventId = 7002, Level = LogLevel.Error, Message = "The publication of {Source} did not complete: {Reason}")]
	public static partial void SourceNotPublished(ILogger logger, Exception? exception, SourceKind source, string reason);

	/// <summary>
	/// Logs a retry that was skipped because a newer run of the job exists.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="area">The code of the area.</param>
	/// <param name="job">The refresh job.</param>
	[LoggerMessage(EventId = 7003, Level = LogLevel.Information, Message = "The retry of {Area}/{Job} was skipped: a newer run exists")]
	public static partial void RetrySkipped(ILogger logger, string area, RefreshJob job);

	/// <summary>
	/// Logs a run that could not be finished, so the pipeline tries to abandon it instead.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The exception that ended the attempt, if any.</param>
	/// <param name="runId">The identifier of the run.</param>
	/// <param name="reason">Why it failed.</param>
	[LoggerMessage(EventId = 7004, Level = LogLevel.Error, Message = "The run {RunId} could not be finished: {Reason}")]
	public static partial void RunNotFinished(ILogger logger, Exception? exception, Guid runId, string reason);

	/// <summary>
	/// Logs a run that could neither be finished nor abandoned; the next start abandons it once it is stuck.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The exception that ended the attempt, if any.</param>
	/// <param name="runId">The identifier of the run.</param>
	/// <param name="reason">Why it failed.</param>
	[LoggerMessage(EventId = 7005, Level = LogLevel.Error, Message = "The run {RunId} could not be abandoned: {Reason}")]
	public static partial void RunNotAbandoned(ILogger logger, Exception? exception, Guid runId, string reason);

	/// <summary>
	/// Logs a completeness check of the municipal runs that failed; the run itself is not changed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The exception, or <see langword="null"/>.</param>
	/// <param name="reason">Why it failed, a failure code or an exception type.</param>
	[LoggerMessage(EventId = 7006, Level = LogLevel.Warning, Message = "The check that all municipal runs succeeded did not complete: {Reason}")]
	public static partial void MunicipalSetNotChecked(ILogger logger, Exception? exception, string reason);

	/// <summary>
	/// Logs that the step after a run that used a delivery of the City documents failed (ADR-0053).
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The exception, or <see langword="null"/>.</param>
	/// <param name="runId">The identifier of the run.</param>
	/// <param name="reason">Why it failed, a failure code or an exception type.</param>
	[LoggerMessage(EventId = 7007, Level = LogLevel.Warning, Message = "The step after run {RunId} used the delivered City documents did not complete: {Reason}")]
	public static partial void DeliveryNotContinued(ILogger logger, Exception? exception, Guid runId, string reason);
	#endregion
}
