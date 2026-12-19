using FluentValidation;
using ParkingTracker.Domain.Features.Availability.Services;

namespace ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailabilityTotals;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="GetAvailabilityTotalsQuery"/> that looks back less than one day or more than the days the totals are kept.
/// </summary>
public sealed class GetAvailabilityTotalsQueryValidator : AbstractValidator<GetAvailabilityTotalsQuery>
{
	#region Constants
	/// <summary>
	/// The most days the totals may look back: the days they are kept.
	/// </summary>
	public const int MaximumDays = AvailabilityThresholds.TotalsRetentionDays;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetAvailabilityTotalsQueryValidator"/> class.
	/// </summary>
	public GetAvailabilityTotalsQueryValidator()
	{
		_ = RuleFor(query => query.Days).InclusiveBetween(1, MaximumDays);
	}
	#endregion
}
