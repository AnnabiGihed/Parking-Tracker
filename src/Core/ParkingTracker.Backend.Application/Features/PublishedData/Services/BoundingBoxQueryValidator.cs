using FluentValidation;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rule every box query shares: the bounding box is present and passes <see cref="BoundingBoxText"/>. A query derives
///              a closed validator from it, because the validators of the assembly are found by their closed type.
/// </summary>
/// <typeparam name="TQuery">The query to validate.</typeparam>
public abstract class BoundingBoxQueryValidator<TQuery> : AbstractValidator<TQuery>
	where TQuery : IBoundingBoxQuery
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="BoundingBoxQueryValidator{TQuery}"/> class.
	/// </summary>
	protected BoundingBoxQueryValidator()
	{
		_ = RuleFor(query => query.BoundingBox).Custom((text, context) =>
		{
			if (!BoundingBoxText.TryParse(text, out _, out var problem))
			{
				context.AddFailure("BoundingBox", problem);
			}
		});
	}
	#endregion
}
