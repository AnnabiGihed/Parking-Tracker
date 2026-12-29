using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Queries.GetCarAnswer;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Answers for the parked car with the owner's card (ADR-0058). The car and the card are read while the car is held; the
///              decision is made without holding it, because it takes a while, and counts only when the car is still the same
///              afterwards.
/// </summary>
public sealed class GetCarAnswerQueryHandler : IQueryHandler<GetCarAnswerQuery, CarAnswerResponse>
{
	#region Constants
	/// <summary>
	/// How often a car that changes while it is decided for is decided again. Each attempt costs a whole decision, and a car that
	/// still changes after these is answered as unavailable, so that the request ends.
	/// </summary>
	public const int MaxAttempts = 3;
	#endregion

	#region Fields
	/// <summary>
	/// Holds the car the account works on.
	/// </summary>
	private readonly CarSessionAccess cars;

	/// <summary>
	/// The parked cars.
	/// </summary>
	private readonly ResourceStore<AccountParkingSession> sessions;

	/// <summary>
	/// The cards.
	/// </summary>
	private readonly ResourceStore<AccountCard> cards;

	/// <summary>
	/// Decides for the place of the car.
	/// </summary>
	private readonly IPublishedDecisionEngine engine;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetCarAnswerQueryHandler"/> class.
	/// </summary>
	/// <param name="cars">Holds the car the account works on.</param>
	/// <param name="sessions">The parked cars.</param>
	/// <param name="cards">The cards.</param>
	/// <param name="engine">Decides for the place of the car.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetCarAnswerQueryHandler(CarSessionAccess cars, ResourceStore<AccountParkingSession> sessions, ResourceStore<AccountCard> cards, IPublishedDecisionEngine engine, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(cars);
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(cards);
		ArgumentNullException.ThrowIfNull(engine);
		ArgumentNullException.ThrowIfNull(clock);
		this.cars = cars;
		this.sessions = sessions;
		this.cards = cards;
		this.engine = engine;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<CarAnswerResponse>> Handle(GetCarAnswerQuery request, CancellationToken cancellationToken)
	{
		for (var attempt = 1; attempt <= MaxAttempts; attempt++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var read = await ReadAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
			if (read.IsFailure)
			{
				return Result.Failure<CarAnswerResponse>(read.Error, read.ResultExceptionType);
			}

			var car = read.Value;
			var now = clock.GetUtcNow();
			var decided = await engine.DecideAsync(car.Card, new GeoPoint(car.Session.Latitude, car.Session.Longitude), AccuracyOf(car.Session), cancellationToken).ConfigureAwait(false);
			var again = await ReadAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
			if (again.IsFailure)
			{
				return Result.Failure<CarAnswerResponse>(again.Error, again.ResultExceptionType);
			}

			if (again.Value.Access == car.Access && again.Value.Revision == car.Revision)
			{
				return decided.IsFailure
					? Result.Failure<CarAnswerResponse>(decided.Error, ResultExceptionType.Conflict)
					: CarAnswerMapper.ToResponse(decided.Value, car.Session.ParkedAt, now);
			}
		}

		return Result.Failure<CarAnswerResponse>(CarShareErrors.AnswerUnavailable, ResultExceptionType.Conflict);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gives the accuracy the decision is made with, as the phone's planner does: none for a confirmed space, otherwise at most
	/// what the decision accepts.
	/// </summary>
	/// <param name="session">The parking session.</param>
	/// <returns>The accuracy in metres, or <see langword="null"/>.</returns>
	private static double? AccuracyOf(ParkingSessionDocument session)
	{
		return session.SpaceConfirmed || session.AccuracyMeters is not { } accuracy
			? null
			: Math.Min(accuracy, SpotDecider.MaxGpsAccuracyMetres);
	}

	/// <summary>
	/// Reads the shared car and the owner's card while the car is held. A card that cannot be read counts as none, so that the
	/// answer does not tell the two apart.
	/// </summary>
	/// <param name="accountId">The calling account.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with what was read; not a member or no parked car are failures.</returns>
	private async Task<Result<SharedCar>> ReadAsync(Guid accountId, CancellationToken cancellationToken)
	{
		var entered = await cars.EnterForReadAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (entered.IsFailure)
		{
			return Result.Failure<SharedCar>(entered.Error, entered.ResultExceptionType);
		}

		using var held = entered.Value;
		var access = held.Access;
		if (!access.IsMember)
		{
			return Result.Failure<SharedCar>(CarShareErrors.NotMember, ResultExceptionType.NotFound);
		}

		var row = await sessions.ReadAsync(access.CarAccountId, cancellationToken).ConfigureAwait(false);
		if (row is null)
		{
			return Result.Failure<SharedCar>(AccountResourceErrors.SessionNotFound, ResultExceptionType.NotFound);
		}

		var session = sessions.Open<ParkingSessionDocument>(access.CarAccountId, row);
		if (session.IsFailure)
		{
			return Result.Failure<SharedCar>(session.Error);
		}

		var cardRow = await cards.ReadAsync(access.CarAccountId, cancellationToken).ConfigureAwait(false);
		var card = cardRow is null ? null : cards.Open<StoredCard>(access.CarAccountId, cardRow);
		return new SharedCar(access, row.Revision, session.Value, card is { IsSuccess: true } ? card.Value.Card : null);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : What an answer is made from.
	/// </summary>
	/// <param name="Access">The car.</param>
	/// <param name="Revision">The revision of the parking session.</param>
	/// <param name="Session">The parking session.</param>
	/// <param name="Card">The owner's card, or <see langword="null"/>.</param>
	private sealed record SharedCar(CarAccess Access, long Revision, ParkingSessionDocument Session, CardDocument? Card);
	#endregion
}
