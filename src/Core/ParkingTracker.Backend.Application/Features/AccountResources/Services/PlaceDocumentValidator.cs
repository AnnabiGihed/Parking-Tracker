using FluentValidation;
using ParkingTracker.Backend.Application.Features.Accounts.Commands.SaveProfile;
using ParkingTracker.Backend.Application.Resources;
using ParkingTracker.Contracts.Features.AccountResources;
using SavedPlaceEntity = ParkingTracker.Domain.Features.SavedPlaces.Aggregates.SavedPlace;
using SavedPlacesList = ParkingTracker.Domain.Features.SavedPlaces.Aggregates.SavedPlaces;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Checks a place that the phone writes (ADR-0043): the label and the address text within their lengths and the coordinates
///              inside the Brussels box, edges included. The messages never repeat a value of the place.
/// </summary>
public sealed class PlaceDocumentValidator : AbstractValidator<PlaceDocument>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PlaceDocumentValidator"/> class.
	/// </summary>
	public PlaceDocumentValidator()
	{
		var box = SavedPlacesList.BrusselsBox;
		_ = RuleFor(place => place.Label).MaximumLength(SavedPlaceEntity.MaximumLabelLength).WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.TextAtMost, SavedPlaceEntity.MaximumLabelLength));
		_ = RuleFor(place => place.AddressText).MaximumLength(ProfileDocumentValidator.MaximumAddressTextLength).WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.TextAtMost, ProfileDocumentValidator.MaximumAddressTextLength));
		_ = RuleFor(place => place.Latitude).InclusiveBetween(box.South, box.North).WithMessage(_ => ValidationTexts.LatitudeOutsideBrussels);
		_ = RuleFor(place => place.Longitude).InclusiveBetween(box.West, box.East).WithMessage(_ => ValidationTexts.LongitudeOutsideBrussels);
	}
	#endregion
}
