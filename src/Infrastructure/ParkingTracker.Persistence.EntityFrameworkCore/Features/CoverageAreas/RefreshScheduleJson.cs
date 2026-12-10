using System.Text.Json;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.CoverageAreas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes the schedules of a coverage area as the JSON document of its <c>Schedules</c> column and reads them back
///              through <see cref="RefreshSchedule.Create"/>, so a stored schedule is as valid as a new one. The keys are the names
///              of the refresh jobs, which are never renamed, and the values hold the cron expression and the enabled flag.
/// </summary>
internal static class RefreshScheduleJson
{
	#region Public Methods
	/// <summary>
	/// Writes schedules as a JSON object.
	/// </summary>
	/// <param name="schedules">The schedule of each job.</param>
	/// <returns>The JSON text.</returns>
	public static string Write(IReadOnlyDictionary<RefreshJob, RefreshSchedule> schedules)
	{
		ArgumentNullException.ThrowIfNull(schedules);
		var documents = schedules
			.OrderBy(pair => pair.Key)
			.ToDictionary(pair => pair.Key.ToString(), pair => new ScheduleDocument(pair.Value.CronExpression, pair.Value.Enabled), StringComparer.Ordinal);
		return JsonSerializer.Serialize(documents);
	}

	/// <summary>
	/// Reads schedules from the JSON object <see cref="Write"/> produced.
	/// </summary>
	/// <param name="json">The JSON text.</param>
	/// <returns>The schedule of each job.</returns>
	/// <exception cref="InvalidOperationException">The document holds a job or a cron expression that is not valid, which only a manual edit of the column can cause.</exception>
	public static Dictionary<RefreshJob, RefreshSchedule> Read(string json)
	{
		var documents = JsonSerializer.Deserialize<Dictionary<string, ScheduleDocument>>(json) ?? new(StringComparer.Ordinal);
		var schedules = new Dictionary<RefreshJob, RefreshSchedule>();
		foreach (var (name, document) in documents)
		{
			if (!Enum.TryParse<RefreshJob>(name, out var job))
			{
				throw new InvalidOperationException($"The stored schedules name an unknown refresh job: {name}.");
			}

			var schedule = RefreshSchedule.Create(document.Cron, document.Enabled);
			schedules[job] = schedule.IsSuccess
				? schedule.Value
				: throw new InvalidOperationException($"The stored schedule of {name} is not valid: {document.Cron}.");
		}

		return schedules;
	}

	/// <summary>
	/// Tells whether two sets of schedules hold the same schedule for the same jobs.
	/// </summary>
	/// <param name="left">The first set.</param>
	/// <param name="right">The second set.</param>
	/// <returns><see langword="true"/> when both sets are equal.</returns>
	public static bool AreEqual(IReadOnlyDictionary<RefreshJob, RefreshSchedule>? left, IReadOnlyDictionary<RefreshJob, RefreshSchedule>? right)
	{
		if (left is null || right is null)
		{
			return left is null && right is null;
		}

		return left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out var other) && pair.Value == other);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The stored shape of one schedule.
	/// </summary>
	/// <param name="Cron">The cron expression.</param>
	/// <param name="Enabled">Whether the job runs.</param>
	private sealed record ScheduleDocument(string Cron, bool Enabled);
	#endregion
}
