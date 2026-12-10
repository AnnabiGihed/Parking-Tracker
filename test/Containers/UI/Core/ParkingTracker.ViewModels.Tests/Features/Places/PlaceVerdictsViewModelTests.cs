using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Domain.Features.SavedPlaces.Aggregates;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.Errors;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Places;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="PlaceVerdictsViewModel"/> and <see cref="PlaceVerdict"/>: the words and tone of each verdict, a
///              spinner while the answer is read, "Retry" with a reason on failure and never free, the nearest free spot for a place that
///              is not free itself (or "No free spot"), no search for a free place or an answer that comes from the card, the log of a
///              failure without personal data, the retry of one place, the cache of two minutes on a fake clock, the limit of ten places
///              and the limit of three decisions at a time.
/// </summary>
public sealed class PlaceVerdictsViewModelTests : IDisposable
{
	#region Test Infrastructure
	/// <summary>
	/// The moment every test starts at.
	/// </summary>
	private static readonly DateTimeOffset Start = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// The mediator substitute that answers the decisions.
	/// </summary>
	private readonly ISender sender = Substitute.For<ISender>();

	/// <summary>
	/// The fake clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(Start);

	/// <summary>
	/// The shared view models, of which the tests use the card.
	/// </summary>
	private readonly UiFixture fixture = new();

	/// <summary>
	/// Initializes a new instance of the <see cref="PlaceVerdictsViewModelTests"/> class; a search finds no free spot until a test says otherwise.
	/// </summary>
	public PlaceVerdictsViewModelTests() => AnswerSpots();

	/// <inheritdoc />
	public void Dispose() => fixture.Dispose();

	/// <summary>
	/// Makes every free-spot search answer with the given spots.
	/// </summary>
	/// <param name="spots">The spots to answer with, nearest first.</param>
	private void AnswerSpots(params FreeSpot[] spots) =>
		sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<FreeSpot>>(spots));

	/// <summary>
	/// Builds a free spot.
	/// </summary>
	/// <param name="metres">The distance from the place.</param>
	/// <returns>The spot, on the Rue de la Gare.</returns>
	private static FreeSpot Spot(double metres) => new(new GeoPoint(50.81, 4.36), metres, "Rue de la Gare", "ETTERBEEK", "Rue de la Gare");

	/// <summary>
	/// Builds the view model over the substitutes.
	/// </summary>
	/// <param name="logger">The logger to use, or <see langword="null"/> for one that drops everything.</param>
	/// <returns>The view model.</returns>
	private PlaceVerdictsViewModel Create(ILogger<PlaceVerdictsViewModel>? logger = null) => new(sender, clock, fixture.Card, logger ?? NullLogger<PlaceVerdictsViewModel>.Instance);

	/// <summary>
	/// Builds a saved place at a distinct position.
	/// </summary>
	/// <param name="index">The number of the place, which sets its position.</param>
	/// <param name="kind">The kind of place.</param>
	/// <returns>The place.</returns>
	private static PlaceShortcut Place(int index, PlaceKind kind = PlaceKind.Favourite) =>
		new(SavedPlaceId.New(), kind, "Place " + index, new GeoPoint(50.80 + (index * 0.001), 4.35), "Rue " + index);

	/// <summary>
	/// Makes every decision answer with a verdict.
	/// </summary>
	/// <param name="decision">The decision to answer with.</param>
	private void Answer(SpotDecision decision) =>
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(decision));

	/// <summary>
	/// Builds a decision that is in a zone, as a street read from the map is.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <returns>The decision.</returns>
	private static SpotDecision InZone(Verdict verdict)
	{
		var surface = new ZoneSurface("1", "Avenue Louise", "Louizalaan", "IXELLES", 1, null, new SurfaceShape([]));
		return SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable), new ZoneReading(surface, null, null));
	}

	/// <summary>
	/// Matches the decision query of a place by its position, with no accuracy as a saved place has none.
	/// </summary>
	/// <param name="place">The saved place.</param>
	/// <returns>The argument matcher.</returns>
	private static DecideSpotQuery At(PlaceShortcut place) =>
		Arg.Is<DecideSpotQuery>(query => Math.Abs(query.Latitude - place.Point.Latitude) < 1e-9 && Math.Abs(query.Longitude - place.Point.Longitude) < 1e-9 && query.AccuracyMeters == null);
	#endregion

	#region Verdict Tests
	/// <summary>
	/// Verifies the words, the tone and the problem of every verdict, with the tone of the verdict banner.
	/// </summary>
	/// <param name="verdict">The verdict of the decision.</param>
	/// <param name="text">The words expected.</param>
	/// <param name="tone">The tone expected.</param>
	/// <param name="problem">The problem expected.</param>
	[Theory]
	[MemberData(nameof(ExpectedChips))]
	public void From_Decision_ShouldGiveTheWordsAndToneOfTheBanner(Verdict verdict, string text, string tone, PlaceProblem problem)
	{
		var chip = PlaceVerdict.From(InZone(verdict));

		chip.Text.Should().Be(text);
		chip.Tone.Should().Be(tone);
		chip.Problem.Should().Be(problem);
		chip.IsLoading.Should().BeFalse();
	}

	/// <summary>
	/// Gets the expected chip of every verdict of the Domain; a verdict without an entry fails the discovery of the theory, so that a new
	/// verdict cannot be added without a decision about its chip.
	/// </summary>
	public static TheoryData<Verdict, string, string, PlaceProblem> ExpectedChips
	{
		get
		{
			Dictionary<Verdict, (string Text, string Tone, PlaceProblem Problem)> expected = new()
			{
				[Verdict.Free] = ("Free", "free", PlaceProblem.None),
				[Verdict.FreeNow] = ("Free", "free", PlaceProblem.None),
				[Verdict.TimeLimited] = ("Free", "free", PlaceProblem.None),
				[Verdict.Pay] = ("Pay", "pay", PlaceProblem.None),
				[Verdict.Reserved] = ("Pay", "pay", PlaceProblem.None),
				[Verdict.ParkingDisc] = ("Check", "check", PlaceProblem.None),
				[Verdict.CheckNumber] = ("Check", "check", PlaceProblem.None),
				[Verdict.CheckCard] = ("Check", "check", PlaceProblem.None),
				[Verdict.CheckSigns] = ("Check", "check", PlaceProblem.None),
				[Verdict.CantVerify] = ("Retry", "unknown", PlaceProblem.CantVerify),
			};
			TheoryData<Verdict, string, string, PlaceProblem> data = [];
			foreach (var verdict in Enum.GetValues<Verdict>())
			{
				var (text, tone, problem) = expected[verdict];
				data.Add(verdict, text, tone, problem);
			}

			return data;
		}
	}

	/// <summary>
	/// Verifies that a free spot nearby gives a free chip with the distance, and the street and distance as the line under the row.
	/// </summary>
	[Fact]
	public void Nearby_Spot_ShouldGiveAFreeChipWithTheStreetAndTheDistance()
	{
		var chip = PlaceVerdict.Nearby(Spot(120));

		chip.Text.Should().Be("Free · 120 m");
		chip.Tone.Should().Be("free");
		chip.Problem.Should().Be(PlaceProblem.None);
		chip.Reason.Should().Be("Free on Rue de la Gare, 120 m away");
		chip.IsAction.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the distance is rounded to whole metres like the free-spot sheet of Here, halves away from zero.
	/// </summary>
	/// <param name="metres">The distance of the spot.</param>
	/// <param name="expected">The metres in the chip.</param>
	[Theory]
	[InlineData(119.4, "119")]
	[InlineData(119.5, "120")]
	[InlineData(0.4, "0")]
	[InlineData(1234.56, "1235")]
	public void Nearby_Distance_ShouldBeRoundedToWholeMetres(double metres, string expected)
	{
		var chip = PlaceVerdict.Nearby(Spot(metres));

		chip.Text.Should().Be($"Free · {expected} m");
		chip.Reason.Should().EndWith($", {expected} m away");
	}

	/// <summary>
	/// Verifies that no spot gives the pay tone, and the radius of the search taken from the Domain.
	/// </summary>
	[Fact]
	public void NoSpot_ShouldGiveThePayToneAndTheSearchRadius()
	{
		var chip = PlaceVerdict.NoSpot();

		chip.Text.Should().Be("No free spot");
		chip.Tone.Should().Be("pay");
		chip.Problem.Should().Be(PlaceProblem.None);
		chip.Reason.Should().Be("No free spot for your card within 400 m.");
		chip.IsAction.Should().BeFalse();
		PlaceVerdict.SearchRadiusMetres.Should().Be(400);
	}

	/// <summary>
	/// Verifies that a missing spot or decision is refused.
	/// </summary>
	[Fact]
	public void Factories_NullArgument_ShouldThrow()
	{
		Action nearby = () => PlaceVerdict.Nearby(null!); // null on purpose: proves the guard clause rejects it
		Action answer = () => PlaceVerdict.IsAnswerAtPlace(null!); // null on purpose: proves the guard clause rejects it
		Action from = () => PlaceVerdict.From(null!); // null on purpose: proves the guard clause rejects it

		nearby.Should().Throw<ArgumentNullException>();
		answer.Should().Throw<ArgumentNullException>();
		from.Should().Throw<ArgumentNullException>();
	}

	/// <summary>
	/// Verifies which decisions are final for the place itself, so that no spot is searched for them.
	/// </summary>
	/// <param name="verdict">The verdict of the decision.</param>
	/// <param name="expected">Whether the answer is final.</param>
	[Theory]
	[InlineData(Verdict.Free, true)]
	[InlineData(Verdict.FreeNow, true)]
	[InlineData(Verdict.TimeLimited, true)]
	[InlineData(Verdict.Pay, false)]
	[InlineData(Verdict.Reserved, false)]
	[InlineData(Verdict.ParkingDisc, false)]
	[InlineData(Verdict.CheckSigns, false)]
	public void IsAnswerAtPlace_ZoneDecision_ShouldBeFinalOnlyWhenFree(Verdict verdict, bool expected)
	{
		PlaceVerdict.IsAnswerAtPlace(InZone(verdict)).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that another "can't verify" answer keeps its own detail as the reason.
	/// </summary>
	[Fact]
	public void From_CantVerify_ShouldOfferARetryWithTheDetail()
	{
		var chip = PlaceVerdict.From(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline)));

		chip.Text.Should().Be("Retry");
		chip.Tone.Should().Be("unknown");
		chip.Reason.Should().Be("No internet connection. The app only answers with live data.");
		chip.IsAction.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a failed check offers a retry in the unknown tone, never free.
	/// </summary>
	[Fact]
	public void Failed_ShouldOfferARetryInTheUnknownTone()
	{
		var chip = PlaceVerdict.Failed();

		chip.Text.Should().Be("Retry");
		chip.Tone.Should().Be("unknown");
		chip.Problem.Should().Be(PlaceProblem.Failed);
		chip.Reason.Should().Be("The check did not work. Try again.");
	}

	/// <summary>
	/// Verifies that a pay answer without a zone, which comes from the card, reads Pay and carries its reason.
	/// </summary>
	[Fact]
	public void From_PayWithoutZone_ShouldReadPayWithTheReasonOfTheCard()
	{
		var chip = PlaceVerdict.From(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.CardExpired, ReasonArgument.Date("2026-01-01"))));

		chip.Text.Should().Be("Pay");
		chip.Tone.Should().Be("pay");
		chip.Reason.Should().Be("Your card expired on 01/01/2026.");
		chip.IsAction.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that every verdict of the Domain gives a chip with a known tone, and that only a green verdict is green.
	/// </summary>
	/// <param name="verdict">Each value of <see cref="Verdict"/>.</param>
	[Theory]
	[MemberData(nameof(AllVerdicts))]
	public void From_EveryVerdict_ShouldGiveAKnownTone(Verdict verdict)
	{
		var chip = PlaceVerdict.From(InZone(verdict));

		chip.Tone.Should().BeOneOf("free", "pay", "check", "unknown");
		chip.Text.Should().NotBeNullOrWhiteSpace();
		string.Equals(chip.Tone, "free", StringComparison.Ordinal).Should().Be(verdict is Verdict.Free or Verdict.FreeNow or Verdict.TimeLimited);
	}

	/// <summary>
	/// Gets every verdict of the Domain.
	/// </summary>
	public static TheoryData<Verdict> AllVerdicts => new(Enum.GetValues<Verdict>());
	#endregion

	#region Refresh Tests
	/// <summary>
	/// Verifies that each place is decided at its own position and shows the chip of its verdict.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_Places_ShouldDecideEachAndShowItsChip()
	{
		var home = Place(1, PlaceKind.Home);
		var work = Place(2, PlaceKind.Work);
		sender.Send(At(home), Arg.Any<CancellationToken>()).Returns(Result.Success(InZone(Verdict.Free)));
		sender.Send(At(work), Arg.Any<CancellationToken>()).Returns(Result.Success(InZone(Verdict.Pay)));
		var verdicts = Create();

		await verdicts.RefreshAsync([home, work]);

		verdicts.VerdictOf(home)!.Text.Should().Be("Free");
		verdicts.VerdictOf(work)!.Text.Should().Be("No free spot");
		await sender.Received(1).Send(At(home), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a place that was not decided has no chip.
	/// </summary>
	[Fact]
	public void VerdictOf_NeverDecided_ShouldBeNull()
	{
		Create().VerdictOf(Place(1)).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a place shows the spinner chip until its answer comes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_AnswerPending_ShouldShowTheSpinnerThenTheAnswer()
	{
		var place = Place(1);
		var pending = new TaskCompletionSource<Result<SpotDecision>>();
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(_ => pending.Task);
		var verdicts = Create();

		var refresh = verdicts.RefreshAsync([place]);

		verdicts.VerdictOf(place)!.IsLoading.Should().BeTrue();
		pending.SetResult(Result.Success(InZone(Verdict.Free)));
		await refresh;
		verdicts.VerdictOf(place)!.Text.Should().Be("Free");
	}

	/// <summary>
	/// Verifies that the view model announces the spinner and the answer, so that the rows draw them.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_Places_ShouldAnnounceChanges()
	{
		Answer(InZone(Verdict.Free));
		var verdicts = Create();
		var changes = 0;
		verdicts.Changed += (_, _) => Interlocked.Increment(ref changes);

		await verdicts.RefreshAsync([Place(1)]);

		changes.Should().BeGreaterThanOrEqualTo(2);
	}
	#endregion

	#region Nearest Spot Tests
	/// <summary>
	/// Verifies that a place that is free is the answer and no spot is searched.
	/// </summary>
	/// <param name="verdict">A verdict that is free at the place.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(Verdict.Free)]
	[InlineData(Verdict.FreeNow)]
	[InlineData(Verdict.TimeLimited)]
	public async Task Refresh_FreeAtThePlace_ShouldNotSearch(Verdict verdict)
	{
		var place = Place(1);
		Answer(InZone(verdict));
		var verdicts = Create();

		await verdicts.RefreshAsync([place]);

		verdicts.VerdictOf(place)!.Text.Should().Be("Free");
		verdicts.VerdictOf(place)!.Reason.Should().BeNull();
		await sender.DidNotReceive().Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a place on a building asks for one spot around the saved point and shows it with its street and distance.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_OffStreetWithASpot_ShouldShowTheSpot()
	{
		var place = Place(1, PlaceKind.Home);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		AnswerSpots(Spot(119.6));
		var verdicts = Create();

		await verdicts.RefreshAsync([place]);

		var chip = verdicts.VerdictOf(place)!;
		chip.Text.Should().Be("Free · 120 m");
		chip.Tone.Should().Be("free");
		chip.Reason.Should().Be("Free on Rue de la Gare, 120 m away");
		await sender.Received(1).Send(
			Arg.Is<FindFreeSpotsQuery>(query => Math.Abs(query.Latitude - place.Point.Latitude) < 1e-9 && Math.Abs(query.Longitude - place.Point.Longitude) < 1e-9 && query.Count == 1),
			Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a paid street asks for the nearest free spot and shows it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_PayWithASpot_ShouldShowTheSpot()
	{
		var place = Place(1);
		Answer(InZone(Verdict.Pay));
		AnswerSpots(Spot(250));
		var verdicts = Create();

		await verdicts.RefreshAsync([place]);

		verdicts.VerdictOf(place)!.Text.Should().Be("Free · 250 m");
	}

	/// <summary>
	/// Verifies that a paid street with no spot nearby shows "No free spot" with the radius of the search.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_PayWithNoSpot_ShouldShowNoFreeSpot()
	{
		var place = Place(1);
		Answer(InZone(Verdict.Pay));
		var verdicts = Create();

		await verdicts.RefreshAsync([place]);

		var chip = verdicts.VerdictOf(place)!;
		chip.Text.Should().Be("No free spot");
		chip.Reason.Should().Be("No free spot for your card within 400 m.");
		chip.IsAction.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a card that cannot be used stays a Pay answer with its reason: the search, which finds nothing without a valid
	/// card, is not asked, so the place never reads "No free spot".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_ExpiredCard_ShouldStayPayWithItsReasonAndNotSearch()
	{
		var place = Place(1);
		Answer(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.CardExpired, ReasonArgument.Date("2026-01-01"))));
		var verdicts = Create();

		await verdicts.RefreshAsync([place]);

		var chip = verdicts.VerdictOf(place)!;
		chip.Text.Should().Be("Pay");
		chip.Reason.Should().Be("Your card expired on 01/01/2026.");
		await sender.DidNotReceive().Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a place that cannot be verified, for example without a card or a network, shows "Retry" with the reason and
	/// does not search.
	/// </summary>
	/// <param name="code">The reason of the "can't verify".</param>
	/// <param name="detail">The English text of the reason.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(ReasonCode.Offline, "No internet connection. The app only answers with live data.")]
	[InlineData(ReasonCode.NoCard, "Add your residents' parking card first (Menu > Account > Parking card).")]
	[InlineData(ReasonCode.SourceUnreachable, "Could not reach parking.brussels.")]
	public async Task Refresh_CantVerify_ShouldShowRetryAndNotSearch(ReasonCode code, string detail)
	{
		var place = Place(1);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(code)));
		var verdicts = Create();

		await verdicts.RefreshAsync([place]);

		var chip = verdicts.VerdictOf(place)!;
		chip.Text.Should().Be("Retry");
		chip.Problem.Should().Be(PlaceProblem.CantVerify);
		chip.Reason.Should().Be(detail);
		await sender.DidNotReceive().Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed search shows "Retry", never free, and is logged with the code and the kind of the place only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_SearchFails_ShouldShowRetryAndLogWithoutPersonalData()
	{
		var place = Place(1, PlaceKind.Home);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<IReadOnlyList<FreeSpot>>(new Error("Spots.Failed", "boom")));
		var log = new CapturingLogger<PlaceVerdictsViewModel>();

		var verdicts = Create(log);

		await verdicts.RefreshAsync([place]);

		verdicts.VerdictOf(place).Should().Be(PlaceVerdict.Failed());
		var entry = log.Entries.Should().ContainSingle().Subject;
		entry.Level.Should().Be(LogLevel.Warning);
		entry.Text.Should().Contain("Home").And.Contain("Spots.Failed");
		entry.Text.Should().NotContain(place.Label).And.NotContain(place.AddressText).And.NotContain(place.Point.Latitude.ToString(System.Globalization.CultureInfo.InvariantCulture));
	}

	/// <summary>
	/// Verifies that a search that cannot run, for example because of a street-list problem, shows "Retry" with the reason, is not kept
	/// and is not logged as a warning.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_SearchUnavailable_ShouldShowRetryWithTheReasonAndNotCacheOrLog()
	{
		var place = Place(1);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<IReadOnlyList<FreeSpot>>(SpotSearchErrors.Unavailable("The street list could not be checked.")));
		var log = new CapturingLogger<PlaceVerdictsViewModel>();
		var verdicts = Create(log);

		await verdicts.RefreshAsync([place]);
		await verdicts.RefreshAsync([place]);

		var chip = verdicts.VerdictOf(place)!;
		chip.Text.Should().Be("Retry");
		chip.Problem.Should().Be(PlaceProblem.CantVerify);
		chip.Reason.Should().Be("The street list could not be checked.");
		await sender.Received(2).Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
		log.Entries.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an exception of the search shows "Retry" and is logged with the exception, without personal data.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_SearchThrows_ShouldShowRetryAndLogTheException()
	{
		var place = Place(1, PlaceKind.Work);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>()).Returns<Result<IReadOnlyList<FreeSpot>>>(_ => throw new InvalidOperationException("network"));
		var log = new CapturingLogger<PlaceVerdictsViewModel>();
		var verdicts = Create(log);

		await verdicts.RefreshAsync([place]);

		verdicts.VerdictOf(place).Should().Be(PlaceVerdict.Failed());
		var entry = log.Entries.Should().ContainSingle().Subject;
		entry.Exception.Should().BeOfType<InvalidOperationException>();
		entry.Text.Should().Contain("Work").And.NotContain(place.Label).And.NotContain(place.AddressText);
	}

	/// <summary>
	/// Verifies that a retry of a place with no spot searches again and shows the spot that appeared.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Retry_PlaceWithNoSpot_ShouldSearchAgain()
	{
		var place = Place(1);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);
		AnswerSpots(Spot(60));

		await verdicts.RetryAsync(place);

		verdicts.VerdictOf(place)!.Text.Should().Be("Free · 60 m");
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a failed query shows "Retry", never free.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_QueryFails_ShouldShowRetry()
	{
		var place = Place(1);
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SpotDecision>(new Error("Decide.Failed", "boom")));
		var verdicts = Create();

		await verdicts.RefreshAsync([place]);

		verdicts.VerdictOf(place).Should().Be(PlaceVerdict.Failed());
		verdicts.VerdictOf(place)!.Tone.Should().NotBe("free");
	}

	/// <summary>
	/// Verifies that an unexpected exception of one place shows "Retry" for it and leaves the others decided.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_OnePlaceThrows_ShouldShowRetryAndDecideTheOthers()
	{
		var broken = Place(1);
		var fine = Place(2);
		sender.Send(At(broken), Arg.Any<CancellationToken>()).Returns<Result<SpotDecision>>(_ => throw new InvalidOperationException("network"));
		sender.Send(At(fine), Arg.Any<CancellationToken>()).Returns(Result.Success(InZone(Verdict.Free)));
		var verdicts = Create();

		await verdicts.RefreshAsync([broken, fine]);

		verdicts.VerdictOf(broken).Should().Be(PlaceVerdict.Failed());
		verdicts.VerdictOf(fine)!.Text.Should().Be("Free");
	}

	/// <summary>
	/// Verifies that a cancelled refresh takes the spinner away instead of leaving it on the row.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_Cancelled_ShouldRemoveTheSpinner()
	{
		var place = Place(1);
		using var cancellation = new CancellationTokenSource();
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns<Task<Result<SpotDecision>>>(async call =>
		{
			await cancellation.CancelAsync().ConfigureAwait(false);
			call.Arg<CancellationToken>().ThrowIfCancellationRequested();
			return Result.Success(InZone(Verdict.Free));
		});
		var verdicts = Create();

		var act = () => verdicts.RefreshAsync([place], cancellation.Token);

		await act.Should().ThrowAsync<OperationCanceledException>();
		verdicts.VerdictOf(place).Should().BeNull();
	}
	#endregion

	#region Cache Tests
	/// <summary>
	/// Verifies that a second refresh within two minutes reuses the answers and sends nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_WithinTwoMinutes_ShouldReuseTheAnswer()
	{
		var place = Place(1);
		Answer(InZone(Verdict.Free));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);

		clock.Advance(PlaceVerdictsViewModel.CacheLifetime - TimeSpan.FromSeconds(1));
		await verdicts.RefreshAsync([place]);

		await sender.Received(1).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		verdicts.VerdictOf(place)!.Text.Should().Be("Free");
	}

	/// <summary>
	/// Verifies that after two minutes the place is decided again, and shows the new answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_AfterTwoMinutes_ShouldDecideAgain()
	{
		var place = Place(1);
		Answer(InZone(Verdict.Free));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);
		Answer(InZone(Verdict.Pay));

		clock.Advance(PlaceVerdictsViewModel.CacheLifetime);
		await verdicts.RefreshAsync([place]);

		await sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		verdicts.VerdictOf(place)!.Text.Should().Be("No free spot");
	}

	/// <summary>
	/// Verifies that a "can't verify" answer is not kept, so that reopening the tab tries again at once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_CantVerify_ShouldNotBeCached()
	{
		var place = Place(1);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.SourceUnreachable)));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);

		await verdicts.RefreshAsync([place]);

		await sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the spot found for a place on a building is kept for two minutes like a real answer, without a second search.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_NearbySpot_ShouldBeCached()
	{
		var place = Place(1);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		AnswerSpots(Spot(80));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);

		await verdicts.RefreshAsync([place]);

		await sender.Received(1).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		await sender.Received(1).Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
		verdicts.VerdictOf(place)!.Text.Should().Be("Free · 80 m");
	}

	/// <summary>
	/// Verifies that "No free spot" is kept for two minutes too, and decided again afterwards.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_NoSpot_ShouldBeCachedForTwoMinutes()
	{
		var place = Place(1);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);

		await verdicts.RefreshAsync([place]);
		await sender.Received(1).Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
		clock.Advance(PlaceVerdictsViewModel.CacheLifetime);
		await verdicts.RefreshAsync([place]);

		await sender.Received(2).Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed search is not kept, so that the next opening tries again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_SearchFailed_ShouldNotBeCached()
	{
		var place = Place(1);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<IReadOnlyList<FreeSpot>>(new Error("Spots.Failed", "boom")));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);

		await verdicts.RefreshAsync([place]);

		await sender.Received(2).Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed check is not kept, so that the next opening tries again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_Failed_ShouldNotBeCached()
	{
		var place = Place(1);
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SpotDecision>(new Error("Decide.Failed", "boom")));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);

		await verdicts.RefreshAsync([place]);

		await sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a place that moved is decided again, even within the two minutes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_PlaceMoved_ShouldDecideAgain()
	{
		var place = Place(1);
		Answer(InZone(Verdict.Free));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);
		var moved = place with { Point = new GeoPoint(50.9, 4.4) };

		verdicts.VerdictOf(moved).Should().BeNull();
		await verdicts.RefreshAsync([moved]);

		await sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that saving the card clears the answers, so the chips are decided again with the new card instead of showing a stale verdict.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_CardSavedWithinTwoMinutes_ShouldDecideAgain()
	{
		var place = Place(1);
		Answer(InZone(Verdict.Free));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);
		Answer(InZone(Verdict.Pay));

		await fixture.Card.AnnounceSavedCardAsync(false);
		verdicts.VerdictOf(place).Should().BeNull();
		await verdicts.RefreshAsync([place]);

		await sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		verdicts.VerdictOf(place)!.Text.Should().Be("No free spot");
	}

	/// <summary>
	/// Verifies that a cancelled older refresh does not remove the spinner of a newer refresh of the same place, and that the newer
	/// answer is kept.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_OlderRefreshCancelledDuringNewerOne_ShouldKeepTheSpinnerOfTheNewerOne()
	{
		var place = Place(1);
		using var cancellation = new CancellationTokenSource();
		var newer = new TaskCompletionSource<Result<SpotDecision>>();
		var olderStarted = new TaskCompletionSource();
		var calls = 0;
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns<Task<Result<SpotDecision>>>(async call =>
		{
			if (Interlocked.Increment(ref calls) > 1)
			{
				return await newer.Task.ConfigureAwait(false);
			}

			olderStarted.SetResult();
			await Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>()).ConfigureAwait(false);
			return Result.Success(InZone(Verdict.Pay));
		});
		var verdicts = Create();
		var older = verdicts.RefreshAsync([place], cancellation.Token);
		await olderStarted.Task;
		var newest = verdicts.RefreshAsync([place]);

		await cancellation.CancelAsync();
		var act = () => older;
		await act.Should().ThrowAsync<OperationCanceledException>();

		verdicts.VerdictOf(place)!.IsLoading.Should().BeTrue();
		newer.SetResult(Result.Success(InZone(Verdict.Free)));
		await newest;
		verdicts.VerdictOf(place)!.Text.Should().Be("Free");
	}
	#endregion

	#region Retry Tests
	/// <summary>
	/// Verifies that a retry forgets the answer of the place, decides it again within the cache time and shows the new answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Retry_PlaceWithAProblem_ShouldDecideAgain()
	{
		var place = Place(1);
		Answer(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline)));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);
		Answer(InZone(Verdict.Free));

		await verdicts.RetryAsync(place);

		await sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		verdicts.VerdictOf(place)!.Text.Should().Be("Free");
	}

	/// <summary>
	/// Verifies that a retry decides again even when the answer is still fresh, and shows the spinner while it runs.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Retry_FreshAnswer_ShouldShowTheSpinnerWhileItRuns()
	{
		var place = Place(1);
		Answer(InZone(Verdict.Free));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);
		var pending = new TaskCompletionSource<Result<SpotDecision>>();
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(_ => pending.Task);

		var retry = verdicts.RetryAsync(place);

		verdicts.VerdictOf(place)!.IsLoading.Should().BeTrue();
		pending.SetResult(Result.Success(InZone(Verdict.Pay)));
		await retry;
		verdicts.VerdictOf(place)!.Text.Should().Be("No free spot");
	}

	/// <summary>
	/// Verifies that a retry without a place is refused.
	/// </summary>
	[Fact]
	public void Retry_NoPlace_ShouldThrow()
	{
		Action act = () => _ = Create().RetryAsync(null!); // null on purpose: proves the guard clause rejects it

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Logging Tests
	/// <summary>
	/// Verifies that a failed query is logged as a warning with the code and the kind of the place, and without its position, address or name.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_QueryFails_ShouldLogAWarningWithoutPersonalData()
	{
		var place = Place(1, PlaceKind.Home);
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SpotDecision>(new Error("Decide.Failed", "boom")));
		var log = new CapturingLogger<PlaceVerdictsViewModel>();

		await Create(log).RefreshAsync([place]);

		var entry = log.Entries.Should().ContainSingle().Subject;
		entry.Level.Should().Be(LogLevel.Warning);
		entry.Text.Should().Contain("Home").And.Contain("Decide.Failed").And.Contain("boom");
		entry.Text.Should().NotContain(place.Label).And.NotContain(place.AddressText).And.NotContain(place.Point.Latitude.ToString(System.Globalization.CultureInfo.InvariantCulture));
	}

	/// <summary>
	/// Verifies that an exception is logged as a warning with the exception, and without personal data.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_QueryThrows_ShouldLogTheException()
	{
		var place = Place(1, PlaceKind.Work);
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns<Result<SpotDecision>>(_ => throw new InvalidOperationException("network"));
		var log = new CapturingLogger<PlaceVerdictsViewModel>();

		await Create(log).RefreshAsync([place]);

		var entry = log.Entries.Should().ContainSingle().Subject;
		entry.Level.Should().Be(LogLevel.Warning);
		entry.Exception.Should().BeOfType<InvalidOperationException>();
		entry.Text.Should().Contain("Work").And.NotContain(place.Label).And.NotContain(place.AddressText);
	}
	#endregion

	#region Limit Tests
	/// <summary>
	/// Verifies that at most ten places are decided, the first ten in the order given.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_MoreThanTenPlaces_ShouldDecideOnlyTheFirstTen()
	{
		Answer(InZone(Verdict.Free));
		var places = Enumerable.Range(1, 12).Select(index => Place(index)).ToList();
		var verdicts = Create();

		await verdicts.RefreshAsync(places);

		await sender.Received(PlaceVerdictsViewModel.MaximumPlaces).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		places.Take(10).Should().OnlyContain(place => verdicts.VerdictOf(place) != null);
		places.Skip(10).Should().OnlyContain(place => verdicts.VerdictOf(place) == null);
	}

	/// <summary>
	/// Verifies that no more than three decisions run at the same time.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_TenPlaces_ShouldRunAtMostThreeAtATime()
	{
		var running = 0;
		var highest = 0;
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns<Task<Result<SpotDecision>>>(async _ =>
		{
			var now = Interlocked.Increment(ref running);
			InterlockedMax(ref highest, now);
			await Task.Delay(20).ConfigureAwait(false);
			Interlocked.Decrement(ref running);
			return Result.Success(InZone(Verdict.Free));
		});
		var places = Enumerable.Range(1, 10).Select(index => Place(index)).ToList();

		await Create().RefreshAsync(places);

		highest.Should().BeInRange(1, PlaceVerdictsViewModel.MaximumParallel);
		running.Should().Be(0);
	}

	/// <summary>
	/// Raises a counter to a value when it is higher.
	/// </summary>
	/// <param name="target">The counter.</param>
	/// <param name="value">The value to keep when higher.</param>
	private static void InterlockedMax(ref int target, int value)
	{
		int seen;
		do
		{
			seen = Volatile.Read(ref target);
		}
		while (value > seen && Interlocked.CompareExchange(ref target, value, seen) != seen);
	}
	#endregion
}
