using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : When a refresh job of a coverage area runs: a cron expression read in Europe/Brussels time, and whether the job is
///              enabled. The jobs host re-registers its recurring jobs from these schedules, so only the shape of the expression is
///              checked here; the scheduler parses it.
/// </summary>
public sealed record RefreshSchedule
{
	#region Constants
	/// <summary>
	/// The time zone every schedule is read in.
	/// </summary>
	public const string TimeZoneId = "Europe/Brussels";

	/// <summary>
	/// The characters a cron field may hold: digits, names (<c>MON</c>, <c>JAN</c>) and the cron operators.
	/// </summary>
	private const string CronOperators = "*,-/?#";
	#endregion

	#region Properties
	/// <summary>
	/// Gets the cron expression, five fields (or six with seconds) separated by single spaces.
	/// </summary>
	public string CronExpression { get; }

	/// <summary>
	/// Gets a value indicating whether the job runs on its schedule; a disabled job still runs when an admin asks.
	/// </summary>
	public bool Enabled { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshSchedule"/> class.
	/// </summary>
	/// <param name="cronExpression">The normalised cron expression.</param>
	/// <param name="enabled">Whether the job runs on its schedule.</param>
	private RefreshSchedule(string cronExpression, bool enabled)
	{
		CronExpression = cronExpression;
		Enabled = enabled;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates a schedule; the fields of the expression are joined by single spaces.
	/// </summary>
	/// <param name="cronExpression">The cron expression, in Europe/Brussels time.</param>
	/// <param name="enabled">Whether the job runs on its schedule.</param>
	/// <returns>The schedule, or a <see cref="CoverageAreaErrors.ScheduleCronInvalid"/> failure.</returns>
	public static Result<RefreshSchedule> Create(string? cronExpression, bool enabled)
	{
		var fields = (cronExpression ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (fields.Length is not (5 or 6) || !fields.All(IsCronField))
		{
			return Result.Failure<RefreshSchedule>(CoverageAreaErrors.ScheduleCronInvalid);
		}

		return new RefreshSchedule(string.Join(' ', fields), enabled);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a field holds only cron characters.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns><see langword="true"/> when every character is a letter, a digit or a cron operator.</returns>
	private static bool IsCronField(string field)
	{
		return field.All(character => char.IsAsciiLetterOrDigit(character) || CronOperators.Contains(character, StringComparison.Ordinal));
	}
	#endregion
}
