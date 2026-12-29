using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Api.E2E.Tests.Features.ApiModeParity;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Infrastructure.PublishedDecisions;
using ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.Parity;
using ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.TestDoubles;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.Api.E2E.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The server's engine for a shared car against the phone's on the recorded parity scenarios (ADR-0058), and the validity of
///              a card just after midnight in Brussels, when the server's own date is still the day before.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CarAnswerParityTests
{
	#region Static Instances
	/// <summary>
	/// The reasons with which the phone says that a source is missing, where the server gives no answer at all.
	/// </summary>
	private static readonly ReasonCode[] MissingSources = [ReasonCode.SourceUnreachable, ReasonCode.SectorMapUnreachable, ReasonCode.AddressesUnreachable, ReasonCode.ReservedSpacesUnreachable];
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarAnswerParityTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CarAnswerParityTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Gives the recorded decisions.
	/// </summary>
	/// <returns>The names of the scenarios.</returns>
	public static IEnumerable<object[]> DecideScenarios() => ParityScenario.NamesOfKind("decide");
	#endregion

	#region Parity Tests
	/// <summary>
	/// Verifies that the server's engine gives the answer the phone's engine gives with the same card at the same place.
	/// </summary>
	/// <param name="name">The scenario.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[MemberData(nameof(DecideScenarios))]
	public async Task Decide_RecordedScenario_ShouldGiveThePhonesAnswer(string name)
	{
		await using var harness = await ApiModeHarness.StartAsync(server, ParityScenario.Load(name));
		var scenario = harness.Scenario;
		var seeder = new ParkingDataSeeder(harness.ConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await ReferenceDataPublisher.PublishAsync(seeder, scenario.Clock);
		}

		var phone = new DecideSpotQueryHandler(harness.Contexts, harness.Runner, new StaticNetworkStatus(true), harness.Clock);
		var expected = (await phone.Handle(new DecideSpotQuery(scenario.Point.Latitude, scenario.Point.Longitude, scenario.Accuracy), CancellationToken.None)).Value;
		await using var scope = harness.Services.CreateAsyncScope();
		var engine = new PublishedDecisionEngine(scope.ServiceProvider.GetRequiredService<ISender>(), scope.ServiceProvider.GetRequiredService<TimeProvider>());

		var actual = await engine.DecideAsync(DocumentOf(scenario), scenario.Point, scenario.Accuracy, CancellationToken.None);

		if (MissingSources.Contains(expected.Reason.Code) || !string.IsNullOrEmpty(expected.Zone?.RuleError))
		{
			actual.Error.Should().Be(CarShareErrors.AnswerUnavailable);
		}
		else
		{
			var moment = scenario.Clock;
			CarAnswerMapper.ToResponse(actual.Value, moment, moment).Should().BeEquivalentTo(CarAnswerMapper.ToResponse(expected, moment, moment));
		}
	}
	#endregion

	#region Card Date Tests
	/// <summary>
	/// Verifies that the card counts by the date in Brussels at 00:30 there: a card that started today is valid, one that ended
	/// yesterday is not. A valid card goes on to the data, of which none is published here; an expired one is answered at once.
	/// </summary>
	/// <param name="utc">00:30 in Brussels, as the server's clock reads it.</param>
	/// <param name="today">The date in Brussels.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("2027-07-14T22:30:00Z", "2027-07-15")]
	[InlineData("2027-01-14T23:30:00Z", "2027-01-15")]
	public async Task Decide_JustAfterMidnightInBrussels_ShouldUseTheBrusselsDate(string utc, string today)
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var moment = DateTimeOffset.Parse(utc, System.Globalization.CultureInfo.InvariantCulture);
		var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await ReferenceDataPublisher.PublishAsync(seeder, moment);
		}

		await using var scope = harness.Factory.Services.CreateAsyncScope();
		var engine = new PublishedDecisionEngine(scope.ServiceProvider.GetRequiredService<ISender>(), new FixedClock(moment));
		var day = DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture);
		var point = new Domain.Features.Shared.ValueObjects.Geo.GeoPoint(50.83, 4.36);

		var startsToday = await engine.DecideAsync(Card(day, day.AddYears(1)), point, null, CancellationToken.None);
		var endedYesterday = await engine.DecideAsync(Card(day.AddYears(-1), day.AddDays(-1)), point, null, CancellationToken.None);

		startsToday.Error.Should().Be(CarShareErrors.AnswerUnavailable);
		endedYesterday.Value.Verdict.Should().Be(Verdict.Pay);
		BrusselsTime.At(moment).Date.Should().Be(day);
		DateOnly.FromDateTime(moment.UtcDateTime).Should().Be(day.AddDays(-1));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes the card of a scenario as the account stores it.
	/// </summary>
	/// <param name="scenario">The scenario.</param>
	/// <returns>The document, or <see langword="null"/> without a card.</returns>
	private static CardDocument? DocumentOf(ParityScenario scenario)
	{
		var card = scenario.Card;
		return card is null
			? null
			: new CardDocument(card.Municipality, card.Sector, card.Period.ValidFrom, card.Period.ValidTo, card.Tolerances, card.Mailles, card.Lims, card.Number, card.Plate);
	}

	/// <summary>
	/// Builds a card of the City.
	/// </summary>
	/// <param name="from">The first day.</param>
	/// <param name="to">The last day.</param>
	/// <returns>The card.</returns>
	private static CardDocument Card(DateOnly from, DateOnly to) => new("bruxelles", "louise", from, to, [], [], [], null, null);
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A clock that stands still, in the zone of a server.
	/// </summary>
	/// <param name="now">The moment.</param>
	private sealed class FixedClock(DateTimeOffset now) : TimeProvider
	{
		#region Properties
		/// <inheritdoc />
		public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
		#endregion

		#region Public Methods
		/// <inheritdoc />
		public override DateTimeOffset GetUtcNow() => now;
		#endregion
	}
	#endregion
}
