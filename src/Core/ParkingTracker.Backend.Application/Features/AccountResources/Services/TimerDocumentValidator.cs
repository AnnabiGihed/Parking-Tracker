using FluentValidation;
using ParkingTracker.Backend.Application.Features.Accounts.Commands.SaveProfile;
using ParkingTracker.Backend.Application.Resources;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Checks the timer of a parking session (ADR-0043): it asks for 5 minutes to one day, the limits of the timer of the
///              domain, and does not end more than a day after the server's clock plus one day, so a stray value is not stored. That it
///              ends after the car was parked needs the session and is checked where both are known.
/// </summary>
public sealed class TimerDocumentValidator : AbstractValidator<TimerDocument>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="TimerDocumentValidator"/> class.
	/// </summary>
	/// <param name="clock">The clock the end is checked against.</param>
	/// <exception cref="ArgumentNullException"><paramref name="clock"/> is <see langword="null"/>.</exception>
	public TimerDocumentValidator(TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(clock);
		_ = RuleFor(timer => timer.Minutes)
			.InclusiveBetween(ParkingTimer.MinimumMinutes, ParkingTimer.MaximumMinutes)
			.WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.TimerMinutesOutsideRange, ParkingTimer.MinimumMinutes, ParkingTimer.MaximumMinutes));
		_ = RuleFor(timer => timer.End)
			.Must(end => end <= clock.GetUtcNow().AddDays(ProfileDocumentValidator.MaximumDaysAhead + 1))
			.WithMessage(_ => ValidationTexts.TimeTooFarAhead);
	}
	#endregion
}
