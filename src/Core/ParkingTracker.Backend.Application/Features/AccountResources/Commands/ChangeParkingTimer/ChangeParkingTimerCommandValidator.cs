using FluentValidation;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.ChangeParkingTimer;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="ChangeParkingTimerCommand"/> whose timer is invalid (see <see cref="TimerDocumentValidator"/>) or whose
///              revision is below 1; a session has no revision 0.
/// </summary>
public sealed class ChangeParkingTimerCommandValidator : AbstractValidator<ChangeParkingTimerCommand>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ChangeParkingTimerCommandValidator"/> class.
	/// </summary>
	/// <param name="clock">The clock the timer is checked against.</param>
	public ChangeParkingTimerCommandValidator(TimeProvider clock)
	{
		_ = RuleFor(command => command.ExpectedRevision).GreaterThanOrEqualTo(1);
		_ = RuleFor(command => command.Timer!).SetValidator(new TimerDocumentValidator(clock)).When(command => command.Timer is not null);
	}
	#endregion
}
