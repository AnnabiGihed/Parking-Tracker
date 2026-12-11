using FluentValidation;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.ChangePlaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="ChangePlacesCommand"/> whose change is missing, whose place is invalid (see
///              <see cref="PlaceDocumentValidator"/>) or whose revision is negative. A change that removes a place carries no place to check.
/// </summary>
public sealed class ChangePlacesCommandValidator : AbstractValidator<ChangePlacesCommand>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ChangePlacesCommandValidator"/> class.
	/// </summary>
	public ChangePlacesCommandValidator()
	{
		var placeValidator = new PlaceDocumentValidator();
		_ = RuleFor(command => command.Change).NotNull();
		_ = RuleFor(command => command.ExpectedRevision).GreaterThanOrEqualTo(0);
		_ = RuleFor(command => command.Change).Custom((change, context) =>
		{
			var place = PlaceOf(change);
			if (place is null)
			{
				return;
			}

			foreach (var failure in placeValidator.Validate(place).Errors)
			{
				context.AddFailure(failure);
			}
		});
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the place a change carries.
	/// </summary>
	/// <param name="change">The change.</param>
	/// <returns>The place, or <see langword="null"/> for a change that removes one.</returns>
	private static PlaceDocument? PlaceOf(PlacesChange? change)
	{
		return change switch
		{
			PlacesChange.SetHome set => set.Place,
			PlacesChange.SetWork set => set.Place,
			PlacesChange.AddFavourite add => add.Place,
			PlacesChange.ReplaceFavourite replace => replace.Place,
			_ => null,
		};
	}
	#endregion
}
