using FluentValidation;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveCard;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="SaveCardCommand"/> whose card is missing or invalid (see <see cref="CardDocumentValidator"/>) or
///              whose condition names a revision below 1; a card has no revision 0 to replace.
/// </summary>
public sealed class SaveCardCommandValidator : AbstractValidator<SaveCardCommand>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SaveCardCommandValidator"/> class.
	/// </summary>
	public SaveCardCommandValidator()
	{
		_ = RuleFor(command => command.Card).NotNull();
		_ = RuleFor(command => command.Card).SetValidator(new CardDocumentValidator()).When(command => command.Card is not null);
		_ = RuleFor(command => command.Condition).NotNull();
		_ = RuleFor(command => command.Condition.ExpectedRevision!.Value)
			.GreaterThanOrEqualTo(1)
			.WithName("Condition.ExpectedRevision")
			.When(command => command.Condition?.ExpectedRevision is not null);
	}
	#endregion
}
