using FluentValidation;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Backend.Application.Resources;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetParkingRules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="GetParkingRulesQuery"/> whose zone code is blank or longer than a zone code can be, or whose
///              <c>at</c> is not a moment; the message never repeats the value.
/// </summary>
public sealed class GetParkingRulesQueryValidator : AbstractValidator<GetParkingRulesQuery>
{
	#region Constants
	/// <summary>
	/// The longest zone code a query may name.
	/// </summary>
	public const int MaximumCodeLength = 40;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetParkingRulesQueryValidator"/> class.
	/// </summary>
	public GetParkingRulesQueryValidator()
	{
		_ = RuleFor(query => query.Code)
			.NotEmpty()
			.MaximumLength(MaximumCodeLength)
			.When(query => query.Code is not null);
		_ = RuleFor(query => query.At)
			.Must(text => BrusselsMoment.TryParse(text, out _))
			.WithMessage(_ => ValidationTexts.MomentInvalid);
	}
	#endregion
}
