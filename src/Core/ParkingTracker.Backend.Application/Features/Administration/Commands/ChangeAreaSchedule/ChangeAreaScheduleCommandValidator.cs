using FluentValidation;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.ChangeAreaSchedule;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="ChangeAreaScheduleCommand"/> without an area code or a cron expression, with a job that is not
///              defined, with an expression longer than <see cref="MaximumCronLength"/> characters, or with one that
///              breaks <see cref="CronScheduleRule"/> (five numeric fields, no run closer than five minutes). The domain keeps its own
///              format check.
/// </summary>
public sealed class ChangeAreaScheduleCommandValidator : AbstractValidator<ChangeAreaScheduleCommand>
{
	#region Constants
	/// <summary>
	/// The longest cron expression accepted.
	/// </summary>
	public const int MaximumCronLength = 100;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ChangeAreaScheduleCommandValidator"/> class.
	/// </summary>
	public ChangeAreaScheduleCommandValidator()
	{
		_ = RuleFor(command => command.AreaCode).NotEmpty();
		_ = RuleFor(command => command.Job).IsInEnum();
		_ = RuleFor(command => command.Cron).NotEmpty().MaximumLength(MaximumCronLength);
		_ = RuleFor(command => command.Cron)
			.Custom((cron, context) =>
			{
				if (!string.IsNullOrWhiteSpace(cron) && cron.Length <= MaximumCronLength && !CronScheduleRule.IsValid(cron, out var problem))
				{
					context.AddFailure(problem);
				}
			});
	}
	#endregion
}
