using FluentValidation;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.Backend.Application.Resources;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.StartRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="StartRefreshRunCommand"/> without an area code, with a job or trigger that is not defined, or
///              that starts a first attempt with the retry trigger.
/// </summary>
public sealed class StartRefreshRunCommandValidator : AbstractValidator<StartRefreshRunCommand>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="StartRefreshRunCommandValidator"/> class.
	/// </summary>
	public StartRefreshRunCommandValidator()
	{
		_ = RuleFor(command => command.AreaCode).NotEmpty();
		_ = RuleFor(command => command.Job).IsInEnum();
		_ = RuleFor(command => command.Trigger).IsInEnum();
		_ = RuleFor(command => command.Trigger)
			.Equal(RunTrigger.Retry)
			.When(command => command.RetryOfRunId is not null)
			.WithMessage(_ => ValidationTexts.RetryTriggerRequired);
		_ = RuleFor(command => command.Trigger)
			.NotEqual(RunTrigger.Retry)
			.When(command => command.RetryOfRunId is null)
			.WithMessage(_ => ValidationTexts.RetryRunRequired);
	}
	#endregion
}
