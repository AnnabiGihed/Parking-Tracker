using FluentValidation;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Backend.Application.Resources;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.ListRefreshRuns;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="ListRefreshRunsQuery"/> with an area code that is not a code, a status that is not defined, a
///              page below 1, or a period that ends before it starts.
/// </summary>
public sealed class ListRefreshRunsQueryValidator : AbstractValidator<ListRefreshRunsQuery>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ListRefreshRunsQueryValidator"/> class.
	/// </summary>
	public ListRefreshRunsQueryValidator()
	{
		_ = RuleFor(query => query.Area)
			.Must(area => AreaCode.Create(area).IsSuccess)
			.When(query => query.Area is not null)
			.WithMessage(_ => ValidationTexts.AreaCodeInvalid);
		_ = RuleFor(query => query.Status).IsInEnum().When(query => query.Status is not null);
		_ = RuleFor(query => query.Page).GreaterThanOrEqualTo(1);
		_ = RuleFor(query => query.To)
			.GreaterThan(query => query.From)
			.When(query => query.From is not null && query.To is not null)
			.WithMessage(_ => ValidationTexts.PeriodOrder);
	}
	#endregion
}
