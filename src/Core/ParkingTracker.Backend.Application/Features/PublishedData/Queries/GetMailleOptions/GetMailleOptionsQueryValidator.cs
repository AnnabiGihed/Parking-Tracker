using FluentValidation;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Backend.Application.Resources;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailleOptions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="GetMailleOptionsQuery"/> whose municipality is missing, is not a valid area code or names the
///              region, which has no mailles.
/// </summary>
public sealed class GetMailleOptionsQueryValidator : AbstractValidator<GetMailleOptionsQuery>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetMailleOptionsQueryValidator"/> class.
	/// </summary>
	public GetMailleOptionsQueryValidator()
	{
		_ = RuleFor(query => query.Municipality)
			.Must(text => AreaCode.Create(text) is { IsSuccess: true } code && !code.Value.IsRegion)
			.WithMessage(_ => ValidationTexts.MunicipalityCodeInvalid);
	}
	#endregion
}
