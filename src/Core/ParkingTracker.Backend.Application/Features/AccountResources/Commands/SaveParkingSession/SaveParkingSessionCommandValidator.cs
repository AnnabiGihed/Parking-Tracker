using FluentValidation;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveParkingSession;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="SaveParkingSessionCommand"/> whose session is missing or invalid (see
///              <see cref="ParkingSessionDocumentValidator"/>) or whose condition names a revision below 1.
/// </summary>
public sealed class SaveParkingSessionCommandValidator : AbstractValidator<SaveParkingSessionCommand>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SaveParkingSessionCommandValidator"/> class.
	/// </summary>
	/// <param name="clock">The clock the session is checked against.</param>
	public SaveParkingSessionCommandValidator(TimeProvider clock)
	{
		_ = RuleFor(command => command.Session).NotNull();
		_ = RuleFor(command => command.Session).SetValidator(new ParkingSessionDocumentValidator(clock)).When(command => command.Session is not null);
		_ = RuleFor(command => command.Condition).NotNull();
		_ = RuleFor(command => command.Condition.ExpectedRevision!.Value)
			.GreaterThanOrEqualTo(1)
			.WithName("Condition.ExpectedRevision")
			.When(command => command.Condition?.ExpectedRevision is not null);
	}
	#endregion
}
