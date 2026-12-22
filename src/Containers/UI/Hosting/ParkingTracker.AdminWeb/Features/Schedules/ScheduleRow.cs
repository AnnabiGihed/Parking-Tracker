namespace ParkingTracker.AdminWeb.Features.Schedules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The editable state of one refresh job of one area on the schedules page: the cron expression and the enabled flag as
///              typed, and the outcome of the last save or run request, so each row shows its own error (the API's sentence about a bad
///              expression) or confirmation next to its own fields.
/// </summary>
public sealed class ScheduleRow
{
	#region Properties
	/// <summary>
	/// Gets the code of the area.
	/// </summary>
	public string AreaCode { get; }

	/// <summary>
	/// Gets the refresh job: Daily, Roadworks, CityDocuments, CitySectors or VehicleModels.
	/// </summary>
	public string Job { get; }

	/// <summary>
	/// Gets or sets the cron expression as typed.
	/// </summary>
	public string Cron { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the job runs on its schedule.
	/// </summary>
	public bool Enabled { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether a request of this row is running.
	/// </summary>
	public bool IsBusy { get; set; }

	/// <summary>
	/// Gets or sets the error of the last request of this row, or <see langword="null"/>.
	/// </summary>
	public string? Error { get; set; }

	/// <summary>
	/// Gets or sets the confirmation of the last request of this row, or <see langword="null"/>.
	/// </summary>
	public string? Notice { get; set; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ScheduleRow"/> class.
	/// </summary>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="job">The refresh job.</param>
	/// <param name="cron">The cron expression the API reported.</param>
	/// <param name="enabled">Whether the job runs on its schedule.</param>
	public ScheduleRow(string areaCode, string job, string cron, bool enabled)
	{
		AreaCode = areaCode;
		Job = job;
		Cron = cron;
		Enabled = enabled;
	}
	#endregion
}
