using FluentValidation;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Backend.Application.Resources;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.ListDatasets;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="ListDatasetsQuery"/> with an area code that is not a code, or a source or a status that is not
///              defined.
/// </summary>
public sealed class ListDatasetsQueryValidator : AbstractValidator<ListDatasetsQuery>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ListDatasetsQueryValidator"/> class.
	/// </summary>
	public ListDatasetsQueryValidator()
	{
		_ = RuleFor(query => query.Area)
			.Must(area => AreaCode.Create(area).IsSuccess)
			.When(query => query.Area is not null)
			.WithMessage(_ => ValidationTexts.AreaCodeInvalid);
		_ = RuleFor(query => query.Source).IsInEnum().When(query => query.Source is not null);
		_ = RuleFor(query => query.Status).IsInEnum().When(query => query.Status is not null);
	}
	#endregion
}
