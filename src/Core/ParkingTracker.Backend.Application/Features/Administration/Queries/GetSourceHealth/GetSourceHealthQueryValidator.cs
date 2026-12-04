using FluentValidation;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.GetSourceHealth;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="GetSourceHealthQuery"/> that looks back less than one day or more than
///              <see cref="MaximumDays"/>, the history the cleanup keeps.
/// </summary>
public sealed class GetSourceHealthQueryValidator : AbstractValidator<GetSourceHealthQuery>
{
	#region Constants
	/// <summary>
	/// The most days the source health may look back.
	/// </summary>
	public const int MaximumDays = 90;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetSourceHealthQueryValidator"/> class.
	/// </summary>
	public GetSourceHealthQueryValidator()
	{
		_ = RuleFor(query => query.Days).InclusiveBetween(1, MaximumDays);
	}
	#endregion
}
