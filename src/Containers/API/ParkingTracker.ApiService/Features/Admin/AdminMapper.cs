using ParkingTracker.ApiService.Features.ParkingData;
using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;

namespace ParkingTracker.ApiService.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the models of the admin use cases into the transport records of the v1 contract. Enumerations are written by
///              name and moments as UTC offsets, like the data endpoints do.
/// </summary>
internal static class AdminMapper
{
	#region Public Methods
	/// <summary>
	/// Maps an area of the overview.
	/// </summary>
	/// <param name="area">The area.</param>
	/// <returns>The transport record.</returns>
	public static AdminAreaResponse ToResponse(AdminAreaView area)
	{
		return new AdminAreaResponse(
			area.AreaCode,
			area.Kind.ToString(),
			area.Schedules.Select(schedule => new AdminScheduleResponse(schedule.Job.ToString(), schedule.Cron, schedule.Enabled)).ToList(),
			ParkingDataMapper.ToResponse(area.Sources));
	}

	/// <summary>
	/// Maps a refresh run.
	/// </summary>
	/// <param name="run">The run.</param>
	/// <returns>The transport record.</returns>
	public static RefreshRunResponse ToResponse(RunSummary run)
	{
		return new RefreshRunResponse(
			run.Id,
			run.AreaCode,
			run.Job.ToString(),
			run.Trigger.ToString(),
			run.Attempt,
			run.ScheduledForDate,
			run.Status.ToString(),
			ToOffset(run.StartedAtUtc),
			run.FinishedAtUtc is { } finished ? ToOffset(finished) : null,
			run.FailureCode);
	}

	/// <summary>
	/// Maps a refresh run with its fetches.
	/// </summary>
	/// <param name="detail">The run and its fetches.</param>
	/// <returns>The transport record.</returns>
	public static RefreshRunDetailResponse ToResponse(RunDetail detail)
	{
		return new RefreshRunDetailResponse(
			ToResponse(detail.Run),
			detail.Fetches
				.Select(fetch => new SourceFetchResponse(
					fetch.Source.ToString(),
					fetch.Outcome.ToString(),
					fetch.Requests,
					fetch.Rows,
					fetch.Bytes,
					fetch.DurationMs,
					fetch.FailureCode,
					fetch.FailureMessage,
					fetch.SnapshotId))
				.ToList());
	}

	/// <summary>
	/// Maps a dataset snapshot.
	/// </summary>
	/// <param name="snapshot">The snapshot.</param>
	/// <returns>The transport record.</returns>
	public static DatasetSnapshotResponse ToResponse(DatasetSummary snapshot)
	{
		return new DatasetSnapshotResponse(
			snapshot.Id,
			snapshot.AreaCode,
			snapshot.Source.ToString(),
			snapshot.Status.ToString(),
			snapshot.RowCount,
			ToOffset(snapshot.FetchedAtUtc),
			snapshot.RejectionCode);
	}

	/// <summary>
	/// Maps the health of one source.
	/// </summary>
	/// <param name="entry">The entry.</param>
	/// <returns>The transport record.</returns>
	public static SourceHealthResponse ToResponse(SourceHealthEntry entry)
	{
		return new SourceHealthResponse(entry.Source.ToString(), entry.Fetches, entry.SuccessRate, entry.MedianDurationMs);
	}

	/// <summary>
	/// Maps the totals of one day of spot availability to their transport record.
	/// </summary>
	/// <param name="total">The totals of the day.</param>
	/// <returns>The transport record.</returns>
	public static AvailabilityDailyTotalResponse ToResponse(DailyTotal total)
	{
		ArgumentNullException.ThrowIfNull(total);
		return new AvailabilityDailyTotalResponse(total.Day, total.EventsReceived, total.EventsCounted, total.SegmentsPublished);
	}

	/// <summary>
	/// Maps an alert.
	/// </summary>
	/// <param name="alert">The alert.</param>
	/// <returns>The transport record.</returns>
	public static AdminAlertResponse ToResponse(AdminAlert alert)
	{
		return new AdminAlertResponse(
			alert.Kind.ToString(),
			alert.AreaCode,
			alert.Source?.ToString(),
			alert.Job?.ToString(),
			alert.Reference,
			alert.Detail,
			alert.SinceUtc is { } since ? ToOffset(since) : null);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Marks a moment read from the database as UTC.
	/// </summary>
	/// <param name="utc">The moment, in UTC.</param>
	/// <returns>The moment with its zero offset.</returns>
	private static DateTimeOffset ToOffset(DateTime utc) => new(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
	#endregion
}
