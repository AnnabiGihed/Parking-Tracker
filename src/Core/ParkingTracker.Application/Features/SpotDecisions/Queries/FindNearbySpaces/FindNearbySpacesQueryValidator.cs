using FluentValidation;

namespace ParkingTracker.Application.Features.SpotDecisions.Queries.FindNearbySpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="FindNearbySpacesQuery"/> whose coordinates are out of range.
/// </summary>
public sealed class FindNearbySpacesQueryValidator : AbstractValidator<FindNearbySpacesQuery>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FindNearbySpacesQueryValidator"/> class.
	/// </summary>
	public FindNearbySpacesQueryValidator()
	{
		RuleFor(query => query.Latitude).InclusiveBetween(-90, 90);
		RuleFor(query => query.Longitude).InclusiveBetween(-180, 180);
	}
	#endregion
}
