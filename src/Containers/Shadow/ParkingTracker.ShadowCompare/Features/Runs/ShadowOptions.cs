namespace ParkingTracker.ShadowCompare.Features.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of the comparison, bound from the section <see cref="SectionName"/>: how many points a run asks about, and
///              the hours of the day it runs in. The default is the plan: hourly at :35, from 07:00 to 22:00 Brussels time, ten points a run.
/// </summary>
public sealed class ShadowOptions
{
	#region Constants
	/// <summary>
	/// The name of the configuration section.
	/// </summary>
	public const string SectionName = "Shadow";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets how many of the committed points a run asks about; the points take turns from run to run.
	/// </summary>
	public int PointsPerRun { get; set; } = 10;

	/// <summary>
	/// Gets or sets the most current roadworks sites a run adds to its points.
	/// </summary>
	public int RoadworkSites { get; set; } = 3;

	/// <summary>
	/// Gets or sets the minute of the hour a run starts at.
	/// </summary>
	public int MinuteOfHour { get; set; } = 35;

	/// <summary>
	/// Gets or sets the first hour, in local time, with a run.
	/// </summary>
	public int FirstHour { get; set; } = 7;

	/// <summary>
	/// Gets or sets the last hour, in local time, with a run.
	/// </summary>
	public int LastHour { get; set; } = 22;

	/// <summary>
	/// Gets or sets the identifier of the time zone of the hours.
	/// </summary>
	public string TimeZone { get; set; } = "Europe/Brussels";

	/// <summary>
	/// Gets or sets a value indicating whether the host runs once at start, before its schedule; for a check by hand.
	/// </summary>
	public bool RunOnStart { get; set; }
	#endregion
}
