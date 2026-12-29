using ParkingTracker.Application.Features.Sectors.Services;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Services;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.PublishedDecisions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Runs the phone's decision engine on the server's published data (ADR-0058), on the Brussels clock. A source that is
///              missing or out of date gives a failure that can be tried again, never a verdict made without it; only the roadworks
///              may be missing, which the decision says.
/// </summary>
public sealed class PublishedDecisionEngine : IPublishedDecisionEngine
{
	#region Static Instances
	/// <summary>
	/// The sources without which a verdict is still given, as the phone does: missing roadworks are noted on the decision, and a
	/// missing City document leaves the street list unverified, which never makes a place free.
	/// </summary>
	private static readonly string[] Optional = [PublishedDataPorts.WorksWhat, PublishedDataPorts.DocumentsWhat];
	#endregion

	#region Fields
	/// <summary>
	/// Sends the queries of the published data.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The Brussels clock.
	/// </summary>
	private readonly ZonedTimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishedDecisionEngine"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries of the published data.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public PublishedDecisionEngine(ISender sender, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(clock);
		this.sender = sender;
		this.clock = new ZonedTimeProvider(clock, BrusselsTime.Zone);
	}
	#endregion

	#region IPublishedDecisionEngine Implementation
	/// <inheritdoc />
	public async Task<Result<SpotDecision>> DecideAsync(CardDocument? card, GeoPoint point, double? accuracyMeters, CancellationToken cancellationToken)
	{
		var ports = new PublishedDataPorts(sender);
		using var checker = new OfficialListChecker(ports);
		var contexts = new DecisionContextFactory(new FixedCardSettingsStore(ToCard(card)), new PublishedReferenceData(sender), checker);
		var runner = new DecisionStepRunner(ports, ports, ports, ports);
		var handler = new DecideSpotQueryHandler(contexts, runner, new AlwaysOnlineNetwork(), clock);
		var result = await handler.Handle(new DecideSpotQuery(point.Latitude, point.Longitude, accuracyMeters), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure || ports.FailedSources.Except(Optional, StringComparer.Ordinal).Any() || result.Value.Reason.Code == ReasonCode.UnexpectedError)
		{
			return Result.Failure<SpotDecision>(CarShareErrors.AnswerUnavailable);
		}

		// Without a card the answer is that of an expired card, so that it does not say which of the two it is.
		return result.Value.Reason.Code == ReasonCode.NoCard
			? SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.NoCardYet))
			: result.Value;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the card of a document, as the phone does.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/>.</param>
	/// <returns>The card, or <see langword="null"/>.</returns>
	private static ParkingCard? ToCard(CardDocument? document)
	{
		return document is null
			? null
			: new ParkingCard(document.Municipality, document.Sector, new CardPeriod(document.ValidFrom, document.ValidTo), [.. document.Tolerances], [.. document.Mailles], [.. document.Lims], document.Number, document.Plate);
	}
	#endregion
}
