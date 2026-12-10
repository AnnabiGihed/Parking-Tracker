using FluentValidation;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Backend.Application.Resources;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetWorks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="GetWorksQuery"/> whose bounding box is missing, malformed, outside Brussels or too large
///              (see <see cref="BoundingBoxText"/>), or whose <c>at</c> is not a moment; the message never repeats the value.
/// </summary>
public sealed class GetWorksQueryValidator : BoundingBoxQueryValidator<GetWorksQuery>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetWorksQueryValidator"/> class.
	/// </summary>
	public GetWorksQueryValidator()
	{
		_ = RuleFor(query => query.At)
			.Must(text => BrusselsMoment.TryParse(text, out _))
			.WithMessage(_ => ValidationTexts.MomentInvalid);
	}
	#endregion
}
