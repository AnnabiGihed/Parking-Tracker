using ParkingTracker.Application.Features.Sectors.Services;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Services;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Infrastructure.PublishedDecisions;
using ParkingTracker.ShadowCompare.Features.Points;

namespace ParkingTracker.ShadowCompare.Features.Engines;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the phone's decision engine over a set of source ports and asks it about one point, the way the parity tests
///              build it: the same factory, step runner and handler, with a fixed card and an always-online network. Called once
///              with the upstream ports and once with the published-data ports.
/// </summary>
public static class ShadowEngine
{
	#region Public Methods
	/// <summary>
	/// Asks an engine about a point.
	/// </summary>
	/// <param name="ports">The source ports of the engine, which record their failures.</param>
	/// <param name="reference">The reference data of the phone.</param>
	/// <param name="card">The card the driver holds, or <see langword="null"/>.</param>
	/// <param name="point">The point.</param>
	/// <param name="clock">The clock; both engines get the same one.</param>
	/// <param name="cancellationToken">Cancels the question.</param>
	/// <returns>The decision and the failures met.</returns>
	/// <exception cref="ArgumentNullException">An argument other than <paramref name="card"/> is <see langword="null"/>.</exception>
	public static async Task<EngineAnswer> AskAsync(RecordingPorts ports, IReferenceData reference, ParkingCard? card, ShadowPoint point, TimeProvider clock, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(ports);
		ArgumentNullException.ThrowIfNull(reference);
		ArgumentNullException.ThrowIfNull(point);
		ArgumentNullException.ThrowIfNull(clock);
		using var checker = new OfficialListChecker(ports);
		var contexts = new DecisionContextFactory(new FixedCardSettingsStore(card), reference, checker);
		var runner = new DecisionStepRunner(ports, ports, ports, ports);
		var handler = new DecideSpotQueryHandler(contexts, runner, new AlwaysOnlineNetwork(), clock);
		var result = await handler.Handle(new DecideSpotQuery(point.Latitude, point.Longitude, null), cancellationToken).ConfigureAwait(false);
		var decision = result.IsSuccess
			? result.Value
			: SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.UnexpectedError));
		return new EngineAnswer(decision, [.. ports.Failures]);
	}
	#endregion
}
