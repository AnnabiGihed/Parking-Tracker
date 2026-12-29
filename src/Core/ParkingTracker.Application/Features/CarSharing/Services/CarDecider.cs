using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Chooses who decides about the parked car (ADR-0058): this phone with the card of its account, or the server for the second
///              person. The answer of the server is kept in memory by the callers only.
/// </summary>
public sealed class CarDecider : ICarDecider
{
	#region Static Instances
	/// <summary>
	/// How long a background caller waits for the configuration, for the side of the shared car and for the answer of the server.
	/// </summary>
	public static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(5);
	#endregion

	#region Fields
	/// <summary>
	/// Sends the decision of this account.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The side of the shared car.
	/// </summary>
	private readonly ICarShareStore store;

	/// <summary>
	/// The server.
	/// </summary>
	private readonly ICarShareClient client;

	/// <summary>
	/// The client configuration.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// The parked car.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarDecider"/> class.
	/// </summary>
	/// <param name="sender">Sends the decision of this account.</param>
	/// <param name="store">The side of the shared car.</param>
	/// <param name="client">The server.</param>
	/// <param name="config">The client configuration.</param>
	/// <param name="settings">The parked car.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CarDecider(ISender sender, ICarShareStore store, ICarShareClient client, IClientConfigProvider config, ISettingsStore settings, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(clock);
		this.sender = sender;
		this.store = store;
		this.client = client;
		this.config = config;
		this.settings = settings;
		this.clock = clock;
	}
	#endregion

	#region ICarDecider Implementation
	/// <inheritdoc />
	public async Task<CarShareRole?> ReadRoleAsync(CancellationToken cancellationToken = default)
	{
		// A process that was started in the background has not heard from the server yet, and one that has run for a while may have missed
		// that sharing was switched on. Either would take sharing for switched off.
		if (!store.IsOfferFresh)
		{
			await WithinLimitAsync(config.RefreshAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
		}

		if (!store.IsSharingPossible)
		{
			return CarShareRole.None;
		}

		// A read that fails or takes too long leaves the last known side in force. Without a sign-in there is no share to speak of.
		var read = store.RefreshAsync(cancellationToken: cancellationToken);
		var isSignedOut = await WithinLimitAsync(read, cancellationToken).ConfigureAwait(false)
			&& (await read.ConfigureAwait(false)) is { IsFailure: true } failed
			&& string.Equals(failed.Error.Code, AccountErrors.NotSignedInCode, StringComparison.Ordinal);
		return store.Current?.Role ?? (isSignedOut ? CarShareRole.None : null);
	}

	/// <inheritdoc />
	public async Task<CarDecision> DecideAsync(ParkedCar car, double? accuracyMetres, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(car);

		var role = await ReadRoleAsync(cancellationToken).ConfigureAwait(false);
		if (role == CarShareRole.Member)
		{
			return await AskAsync(car, cancellationToken).ConfigureAwait(false);
		}

		var own = await DecideOwnAsync(car, accuracyMetres, cancellationToken).ConfigureAwait(false);

		// With the side never read, the car may be somebody else's: what only the card of this account makes free is not shown as free.
		return role is null && IsFreeByCard(own.Decision)
			? new CarDecision(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.ConnectionLost)), false)
			: own;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the decision of a car that could not be checked.
	/// </summary>
	/// <returns>The decision.</returns>
	private static CarDecision NotChecked() => new(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.SharedNotChecked)), false);

	/// <summary>
	/// Says whether a place is free only because of the card of this account.
	/// </summary>
	/// <param name="decision">The decision made with that card.</param>
	/// <returns>Whether it is.</returns>
	private static bool IsFreeByCard(SpotDecision decision) => decision.Verdict == Verdict.Free && decision.Reason.Code != ReasonCode.FreeZone;

	/// <summary>
	/// Waits for a request for at most <see cref="ReadLimit"/>. The request is left running when it takes longer, so that a
	/// configuration or a side of the car that arrives late is known to the next decision. A later failure of it is observed, so that it is
	/// not reported as unhandled.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>A task with <see langword="false"/> when the request was not waited for to its end.</returns>
	private async Task<bool> WithinLimitAsync(Task request, CancellationToken cancellationToken)
	{
		_ = request.ContinueWith(static faulted => _ = faulted.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		try
		{
			await request.WaitAsync(ReadLimit, clock, cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (TimeoutException)
		{
			// What was known before stays in force.
			return false;
		}
	}

	/// <summary>
	/// Decides with the card of this account.
	/// </summary>
	/// <param name="car">The car.</param>
	/// <param name="accuracyMetres">The accuracy of its position, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Cancels the decision.</param>
	/// <returns>A task with the decision.</returns>
	private async Task<CarDecision> DecideOwnAsync(ParkedCar car, double? accuracyMetres, CancellationToken cancellationToken)
	{
		var decided = await sender.Send(new DecideSpotQuery(car.Point.Latitude, car.Point.Longitude, accuracyMetres), cancellationToken).ConfigureAwait(false);
		return decided.IsSuccess
			? new CarDecision(decided.Value, true)
			: new CarDecision(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.UnexpectedError)), false);
	}

	/// <summary>
	/// Asks the server. An answer about another parking is not used: the car is read once more, and only when it is still the one asked about
	/// is the question put once more.
	/// </summary>
	/// <param name="car">The car of this phone.</param>
	/// <param name="cancellationToken">Cancels the requests.</param>
	/// <returns>A task with the decision.</returns>
	private async Task<CarDecision> AskAsync(ParkedCar car, CancellationToken cancellationToken)
	{
		for (var attempt = 0; attempt < 2; attempt++)
		{
			var request = client.GetAnswerAsync(cancellationToken);
			if (!await WithinLimitAsync(request, cancellationToken).ConfigureAwait(false))
			{
				break;
			}

			var answer = await request.ConfigureAwait(false);
			if (answer.IsFailure)
			{
				break;
			}

			if (car.IsParkingOf(answer.Value.ParkedAt))
			{
				return new CarDecision(SharedCarDecision.From(answer.Value, clock.GetUtcNow()), true);
			}

			// The answer of another car is never used here: the caller reads the car of now and asks about it.
			if (attempt == 0 && (await settings.GetCarOrNoneAsync().ConfigureAwait(false))?.IsParkingOf(car.Time) != true)
			{
				break;
			}
		}

		return NotChecked();
	}
	#endregion
}
