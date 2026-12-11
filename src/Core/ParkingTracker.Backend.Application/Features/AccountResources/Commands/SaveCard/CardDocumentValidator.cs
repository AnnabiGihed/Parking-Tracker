using System.Linq.Expressions;
using FluentValidation;
using ParkingTracker.Backend.Application.Features.Accounts.Commands.SaveProfile;
using ParkingTracker.Backend.Application.Resources;
using ParkingTracker.Contracts.Features.AccountResources;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveCard;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Checks the residents' card before it is encrypted (ADR-0043): the municipality is present, the texts are within their
///              lengths, the lists have at most 20 items of at most 32 characters, and the first valid day is not after the last. The limits
///              are the ones of the card section of the profile document. The messages never repeat a value of the card.
/// </summary>
public sealed class CardDocumentValidator : AbstractValidator<CardDocument>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CardDocumentValidator"/> class.
	/// </summary>
	public CardDocumentValidator()
	{
		_ = RuleFor(card => card.Municipality).NotEmpty().MaximumLength(ProfileDocumentValidator.MaximumMunicipalityLength).WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.MunicipalityLength, ProfileDocumentValidator.MaximumMunicipalityLength));
		_ = RuleFor(card => card.Sector).MaximumLength(ProfileDocumentValidator.MaximumShortTextLength).WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.TextAtMost, ProfileDocumentValidator.MaximumShortTextLength));
		_ = RuleFor(card => card.Number).MaximumLength(ProfileDocumentValidator.MaximumShortTextLength).WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.TextAtMost, ProfileDocumentValidator.MaximumShortTextLength));
		_ = RuleFor(card => card.Plate).MaximumLength(ProfileDocumentValidator.MaximumPlateLength).WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.TextAtMost, ProfileDocumentValidator.MaximumPlateLength));
		_ = RuleFor(card => card.ValidTo)
			.Must((card, validTo) => card.ValidFrom is null || validTo is null || card.ValidFrom <= validTo)
			.WithMessage(_ => ValidationTexts.CardDatesOrder);
		AddListRules(card => card.Tolerances, nameof(CardDocument.Tolerances));
		AddListRules(card => card.Mailles, nameof(CardDocument.Mailles));
		AddListRules(card => card.Lims, nameof(CardDocument.Lims));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Adds the rules of a list of short texts: present, at most 20 items, each at most 32 characters.
	/// </summary>
	/// <param name="list">Reads the list.</param>
	/// <param name="name">The name of the list, for the messages.</param>
	private void AddListRules(Expression<Func<CardDocument, IEnumerable<string>>> list, string name)
	{
		_ = RuleFor(list).NotNull().Must(items => items is null || items.Count() <= ProfileDocumentValidator.MaximumListItems).WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.ListAtMostItems, name, ProfileDocumentValidator.MaximumListItems));
		_ = RuleForEach(list).NotNull().MaximumLength(ProfileDocumentValidator.MaximumShortTextLength).WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.ListItemAtMostCharacters, name, ProfileDocumentValidator.MaximumShortTextLength));
	}
	#endregion
}
