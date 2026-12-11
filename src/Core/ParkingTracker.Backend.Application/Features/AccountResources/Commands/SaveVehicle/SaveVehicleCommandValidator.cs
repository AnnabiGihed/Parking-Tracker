using FluentValidation;
using ParkingTracker.Backend.Application.Features.Accounts.Commands.SaveProfile;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveVehicle;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="SaveVehicleCommand"/> whose vehicle is missing or outside the limits of the domain (the rules of the
///              vehicle section of the profile document) or whose condition names a revision below 1.
/// </summary>
public sealed class SaveVehicleCommandValidator : AbstractValidator<SaveVehicleCommand>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SaveVehicleCommandValidator"/> class.
	/// </summary>
	/// <param name="clock">The clock.</param>
	public SaveVehicleCommandValidator(TimeProvider clock)
	{
		_ = RuleFor(command => command.Vehicle).NotNull();
		_ = RuleFor(command => command.Vehicle).SetValidator(new ProfileDocumentValidator.VehicleSectionValidator(clock)).When(command => command.Vehicle is not null);
		_ = RuleFor(command => command.Condition).NotNull();
		_ = RuleFor(command => command.Condition.ExpectedRevision!.Value)
			.GreaterThanOrEqualTo(1)
			.WithName("Condition.ExpectedRevision")
			.When(command => command.Condition?.ExpectedRevision is not null);
	}
	#endregion
}
