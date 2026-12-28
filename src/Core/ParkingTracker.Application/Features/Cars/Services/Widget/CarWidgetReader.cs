using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using Pivot.Framework.Application.Abstractions.Messaging;
using PaidHoursCalculator = ParkingTracker.Domain.Features.PaidHours.Services.PaidHours;

namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ICarWidgetReader"/> of the app (ADR-0057). It asks the same spot decision as the screen and the alerts, so
///              the widget holds no rule of its own. The street is the one kept with the car; a car parked on the street is saved without
///              words, so then the street of the surface the decision is based on is used.
/// </summary>
public sealed partial class CarWidgetReader : ICarWidgetReader
{
	#region Fields
	/// <summary>
	/// Tells whether somebody is signed in.
	/// </summary>
	private readonly ISessionTokenStore sessions;

	/// <summary>
	/// The saved settings, which hold the car and the timer.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// Creates the scope that the query is sent in, because this service lives outside the scope of the web view.
	/// </summary>
	private readonly IServiceScopeFactory scopes;

	/// <summary>
	/// Clock that tells whether the timer runs and when the paid hours change.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<CarWidgetReader> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarWidgetReader"/> class.
	/// </summary>
	/// <param name="sessions">Tells whether somebody is signed in.</param>
	/// <param name="settings">The saved settings, which hold the car and the timer.</param>
	/// <param name="scopes">Creates the scope that the query is sent in.</param>
	/// <param name="clock">Clock that tells the current moment.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CarWidgetReader(ISessionTokenStore sessions, ISettingsStore settings, IServiceScopeFactory scopes, TimeProvider clock, ILogger<CarWidgetReader> logger)
	{
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(scopes);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.sessions = sessions;
		this.settings = settings;
		this.scopes = scopes;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region ICarWidgetReader Implementation
	/// <inheritdoc />
	public async Task<CarWidgetContent> ReadAsync(CancellationToken cancellationToken = default)
	{
		var street = string.Empty;
		try
		{
			if (await sessions.GetAsync(cancellationToken).ConfigureAwait(false) is null)
			{
				return new CarWidgetContent(CarWidgetState.SignedOut);
			}

			// Not GetCarOrNoneAsync: a car that cannot be read is not "no car".
			var car = await settings.GetCarAsync().ConfigureAwait(false);
			if (car is null)
			{
				return new CarWidgetContent(CarWidgetState.NoCar);
			}

			street = car.IsInCarPark ? string.Empty : CarWidgetStreet.From(car.Where);
			var timer = await settings.GetTimerAsync().ConfigureAwait(false);
			var now = clock.GetUtcNow();
			DateTimeOffset? timerEnd = timer is not null && timer.End > now ? timer.End : null;
			if (car.IsInCarPark)
			{
				return Parked(string.Empty, CarWidgetStatus.CarPark, timerEnd, null, now);
			}

			var decision = await DecideAsync(car, cancellationToken).ConfigureAwait(false);
			if (street.Length == 0)
			{
				street = StreetOf(decision);
			}

			return decision is null || StatusOf(decision.Verdict) is not { } status
				? new CarWidgetContent(CarWidgetState.Unavailable, street)
				: Parked(street, status, timerEnd, RuleThatCounts(decision, status), now);
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			// Only the type: a message may repeat what was asked, which holds the position.
			LogReadFailed(logger, exception.GetType().Name);
			return new CarWidgetContent(CarWidgetState.Unavailable, street);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Maps a verdict to the status of the widget.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <returns>The status, or <see langword="null"/> when the answer could not be confirmed.</returns>
	private static CarWidgetStatus? StatusOf(Verdict verdict)
	{
		return verdict switch
		{
			Verdict.Free => CarWidgetStatus.Free,
			Verdict.FreeNow => CarWidgetStatus.FreeNow,
			Verdict.Pay => CarWidgetStatus.Pay,
			Verdict.ParkingDisc => CarWidgetStatus.ParkingDisc,
			Verdict.CheckCard => CarWidgetStatus.CheckCard,
			Verdict.CheckSigns or Verdict.TimeLimited => CarWidgetStatus.CheckSigns,
			Verdict.CheckNumber => CarWidgetStatus.CheckNumber,
			Verdict.Reserved => CarWidgetStatus.Reserved,
			_ => null,
		};
	}

	/// <summary>
	/// Gets the rule whose paid hours can change the answer.
	/// </summary>
	/// <param name="decision">The answer.</param>
	/// <param name="status">Its status.</param>
	/// <returns>The rule; <see langword="null"/> when it is not known or the answer does not depend on the hours.</returns>
	private static ParkingRule? RuleThatCounts(SpotDecision decision, CarWidgetStatus status)
	{
		return status is CarWidgetStatus.Free or CarWidgetStatus.Reserved || !string.IsNullOrEmpty(decision.Zone?.RuleError)
			? null
			: decision.TariffRule;
	}

	/// <summary>
	/// Gets the street of the surface the answer is based on, in Dutch for Dutch and otherwise in French.
	/// </summary>
	/// <param name="decision">The answer, or <see langword="null"/>.</param>
	/// <returns>The street, or an empty text.</returns>
	private static string StreetOf(SpotDecision? decision)
	{
		if (decision?.Zone?.Surface is not { } surface)
		{
			return string.Empty;
		}

		var dutch = string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "nl", StringComparison.Ordinal);
		var name = dutch && !string.IsNullOrWhiteSpace(surface.DutchName) ? surface.DutchName : surface.FrenchName;
		return CarWidgetStreet.From(name);
	}

	/// <summary>
	/// Builds the content of a parked car: the time line and the next moment the answer changes.
	/// </summary>
	/// <param name="street">The street, or an empty text.</param>
	/// <param name="status">What applies.</param>
	/// <param name="timerEnd">The end of the running timer, or <see langword="null"/>.</param>
	/// <param name="rule">The rule whose hours count, or <see langword="null"/>.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>The content.</returns>
	private static CarWidgetContent Parked(string street, CarWidgetStatus status, DateTimeOffset? timerEnd, ParkingRule? rule, DateTimeOffset now)
	{
		var start = PaidHoursCalculator.NextStarts(rule, now, 1).Select(moment => (DateTimeOffset?)moment).FirstOrDefault();
		var (kind, at) = (timerEnd, status) switch
		{
			({ } end, _) => (CarWidgetTimeKind.TimerUntil, (DateTimeOffset?)end),
			(null, CarWidgetStatus.FreeNow) when start is not null => (CarWidgetTimeKind.PaidHoursStart, start),
			_ => (CarWidgetTimeKind.None, null),
		};

		// A line that names a weekday reads differently after midnight.
		DateTimeOffset? midnight = at is { } shown && BrusselsTime.At(shown).Date != BrusselsTime.At(now).Date
			? MidnightAfter(now)
			: null;
		var next = new[] { timerEnd, start, PaidHoursCalculator.NextEnd(rule, now), midnight }.Min();
		return new CarWidgetContent(CarWidgetState.Parked, street, status, kind, at, next);
	}

	/// <summary>
	/// Finds the next midnight in Brussels, which the clocks never skip or repeat.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <returns>The midnight.</returns>
	private static DateTimeOffset MidnightAfter(DateTimeOffset now)
	{
		var midnight = BrusselsTime.At(now).Date.AddDays(1).ToDateTime(TimeOnly.MinValue);
		return new DateTimeOffset(midnight, BrusselsTime.Zone.GetUtcOffset(midnight));
	}

	/// <summary>
	/// Asks for the answer of the place of the car.
	/// </summary>
	/// <param name="car">The car.</param>
	/// <param name="cancellationToken">Cancels the query.</param>
	/// <returns>A task with the answer, or <see langword="null"/> when the query failed.</returns>
	private async Task<SpotDecision?> DecideAsync(ParkedCar car, CancellationToken cancellationToken)
	{
		double? accuracy = car.SpaceConfirmed || car.AccuracyMetres is not { } metres ? null : Math.Min(metres, SpotDecider.MaxGpsAccuracyMetres);
		using var scope = scopes.CreateScope();
		var sender = scope.ServiceProvider.GetRequiredService<ISender>();
		var query = new DecideSpotQuery(car.Point.Latitude, car.Point.Longitude, accuracy);
		var decided = await sender.Send(query, cancellationToken).ConfigureAwait(false);
		return decided.IsSuccess ? decided.Value : null;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that reading for the widget failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="failure">The type of the failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Reading the parked car for the widget failed ({Failure})")]
	private static partial void LogReadFailed(ILogger logger, string failure);
	#endregion
}
