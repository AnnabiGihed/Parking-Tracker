using FluentValidation;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Commands.SaveProfile;
using ParkingTracker.Backend.Application.Resources;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveParkingSession;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Checks the parking session before it is encrypted (ADR-0043): a position on Earth, an accuracy of 0 to 10 000 metres, a
///              place label within its length, a parking moment not more than a day ahead of the server, a timer within the limits of
///              the domain that ends after the car was parked, and a decision that holds only codes: the name of a verdict, a reason key
///              of plain characters and at most 8 typed arguments. A sentence cannot be stored there, so the phone writes it in the
///              language of the account. A car park code is one of the known ones and excludes a confirmed space
///              (ADR-0055). The messages never repeat a value of the session.
/// </summary>
public sealed class ParkingSessionDocumentValidator : AbstractValidator<ParkingSessionDocument>
{
	#region Constants
	/// <summary>
	/// The most metres of accuracy a stored fix may have.
	/// </summary>
	public const double MaximumAccuracyMeters = 10000;

	/// <summary>
	/// The longest reason key.
	/// </summary>
	public const int MaximumReasonKeyLength = 64;

	/// <summary>
	/// The most arguments a stored reason has.
	/// </summary>
	public const int MaximumArguments = 8;

	/// <summary>
	/// The longest kind of an argument.
	/// </summary>
	public const int MaximumArgumentKindLength = 32;

	/// <summary>
	/// The longest value of an argument.
	/// </summary>
	public const int MaximumArgumentValueLength = 100;

	/// <summary>
	/// The most degrees of latitude.
	/// </summary>
	private const double MaximumLatitude = 90;

	/// <summary>
	/// The most degrees of longitude.
	/// </summary>
	private const double MaximumLongitude = 180;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingSessionDocumentValidator"/> class.
	/// </summary>
	/// <param name="clock">The clock the moments are checked against.</param>
	/// <exception cref="ArgumentNullException"><paramref name="clock"/> is <see langword="null"/>.</exception>
	public ParkingSessionDocumentValidator(TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(clock);
		_ = RuleFor(session => session.ParkedAt).Must(parkedAt => parkedAt <= clock.GetUtcNow().AddDays(ProfileDocumentValidator.MaximumDaysAhead)).WithMessage(_ => ValidationTexts.TimeTooFarAhead);
		_ = RuleFor(session => session.Latitude).InclusiveBetween(-MaximumLatitude, MaximumLatitude).WithMessage(_ => ValidationTexts.PositionOutsideEarth);
		_ = RuleFor(session => session.Longitude).InclusiveBetween(-MaximumLongitude, MaximumLongitude).WithMessage(_ => ValidationTexts.PositionOutsideEarth);
		_ = RuleFor(session => session.AccuracyMeters).InclusiveBetween(0, MaximumAccuracyMeters).WithMessage(_ => ValidationTexts.AccuracyOutsideRange);
		_ = RuleFor(session => session.PlaceLabel).MaximumLength(ProfileDocumentValidator.MaximumAddressTextLength).WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.TextAtMost, ProfileDocumentValidator.MaximumAddressTextLength));
		_ = RuleFor(session => session.Decision!).SetValidator(new DecisionCodeValidator()).When(session => session.Decision is not null);
		_ = RuleFor(session => session.Timer!).SetValidator(new TimerDocumentValidator(clock)).When(session => session.Timer is not null);
		_ = RuleFor(session => session.Timer)
			.Must((session, timer) => timer is null || timer.End > session.ParkedAt)
			.WithMessage(_ => ValidationTexts.TimerEndNotAfterParked);
		_ = RuleFor(session => session.PlaceKind)
			.Must(kind => kind is null or nameof(ParkingPlaceKind.CarParkGuessed) or nameof(ParkingPlaceKind.CarParkConfirmed))
			.WithMessage(_ => ValidationTexts.PlaceKindInvalid);
		_ = RuleFor(session => session.PlaceKind)
			.Null()
			.When(session => session.SpaceConfirmed)
			.WithMessage(_ => ValidationTexts.CarParkWithConfirmedSpace);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Checks the decision of a parking session: only codes, never a sentence.
	/// </summary>
	private sealed class DecisionCodeValidator : AbstractValidator<DecisionCodeDocument>
	{
		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="DecisionCodeValidator"/> class.
		/// </summary>
		public DecisionCodeValidator()
		{
			_ = RuleFor(decision => decision.Verdict).Must(IsVerdict).WithMessage(_ => ValidationTexts.DecisionCodeInvalid);
			_ = RuleFor(decision => decision.ReasonKey).Must(key => IsCode(key, MaximumReasonKeyLength)).WithMessage(_ => ValidationTexts.DecisionCodeInvalid);
			_ = RuleFor(decision => decision.Arguments).NotNull().Must(arguments => arguments is null || arguments.Count <= MaximumArguments).WithMessage(_ => ResourceTextFormatter.Format(ValidationTexts.DecisionArgumentsAtMost, MaximumArguments));
			_ = RuleForEach(decision => decision.Arguments).NotNull().Must(argument => IsCode(argument.Kind, MaximumArgumentKindLength) && argument.Value is { Length: <= MaximumArgumentValueLength }).WithMessage(_ => ValidationTexts.DecisionCodeInvalid);
		}
		#endregion

		#region Private Helpers
		/// <summary>
		/// Tells whether a text is exactly the name of a verdict.
		/// </summary>
		/// <param name="value">The text.</param>
		/// <returns><see langword="true"/> when it names a member of the verdicts.</returns>
		private static bool IsVerdict(string? value)
		{
			return value is not null && Array.Exists(Enum.GetNames<Verdict>(), name => string.Equals(name, value, StringComparison.Ordinal));
		}

		/// <summary>
		/// Tells whether a text is a code: letters, digits, dots, dashes and underscores, within a length.
		/// </summary>
		/// <param name="value">The text.</param>
		/// <param name="maximumLength">The most characters.</param>
		/// <returns><see langword="true"/> when the text is a non-empty code within the length.</returns>
		private static bool IsCode(string? value, int maximumLength)
		{
			return value is { Length: > 0 } && value.Length <= maximumLength && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');
		}
		#endregion
	}
	#endregion
}
