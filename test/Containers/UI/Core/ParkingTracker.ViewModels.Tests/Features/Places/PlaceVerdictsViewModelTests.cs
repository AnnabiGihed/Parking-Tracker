using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.SavedPlaces.Aggregates;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Places;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="PlaceVerdictsViewModel"/> and <see cref="PlaceVerdict"/>: the words and tone of each verdict, a
///              spinner while the answer is read, "Retry" with a reason on failure and never free, "Set spot" for a place on a building,
///              the log of a failure without personal data, the retry of one place, the cache of two minutes on a fake clock, the
///              limit of ten places and the limit of three decisions at a time.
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

	/// <inheritdoc />
	public void Dispose() => fixture.Dispose();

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
		return SpotDecision.Create(verdict, "detail", new ZoneReading(surface, null, null));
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
	/// Verifies that a place saved on a building shows "Set spot" in the check tone with the reason, and is an action.
	/// </summary>
	[Fact]
	public void From_OffStreet_ShouldAskToSetTheSpot()
	{
		var chip = PlaceVerdict.From(SpotDecision.CantVerify(SpotDecision.OffStreetDetail));

		chip.Text.Should().Be("Set spot");
		chip.Tone.Should().Be("check");
		chip.Problem.Should().Be(PlaceProblem.OffStreet);
		chip.Reason.Should().Be("Saved on a building. Put the pin on the street where you park.");
		chip.IsAction.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that another "can't verify" answer keeps its own detail as the reason.
	/// </summary>
	[Fact]
	public void From_CantVerify_ShouldOfferARetryWithTheDetail()
	{
		var chip = PlaceVerdict.From(SpotDecision.CantVerify(SpotDecision.OfflineDetail));

		chip.Text.Should().Be("Retry");
		chip.Tone.Should().Be("unknown");
		chip.Reason.Should().Be(SpotDecision.OfflineDetail);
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
	/// Verifies that a pay answer without a zone reads like any other pay answer: the chip never guesses more than the verdict says.
	/// </summary>
	[Fact]
	public void From_PayWithoutZone_ShouldReadPay()
	{
		var chip = PlaceVerdict.From(SpotDecision.Create(Verdict.Pay, "The card is not valid yet."));

		chip.Text.Should().Be("Pay");
		chip.Tone.Should().Be("pay");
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
		verdicts.VerdictOf(work)!.Text.Should().Be("Pay");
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
		verdicts.VerdictOf(place)!.Text.Should().Be("Pay");
	}

	/// <summary>
	/// Verifies that a "can't verify" answer is not kept, so that reopening the tab tries again at once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_CantVerify_ShouldNotBeCached()
	{
		var place = Place(1);
		Answer(SpotDecision.CantVerify("offline"));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);

		await verdicts.RefreshAsync([place]);

		await sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a place saved on a building is kept like a real answer, because only editing the place changes it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_OffStreet_ShouldBeCached()
	{
		var place = Place(1);
		Answer(SpotDecision.CantVerify(SpotDecision.OffStreetDetail));
		var verdicts = Create();
		await verdicts.RefreshAsync([place]);

		await verdicts.RefreshAsync([place]);

		await sender.Received(1).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		verdicts.VerdictOf(place)!.Problem.Should().Be(PlaceProblem.OffStreet);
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
		verdicts.VerdictOf(place)!.Text.Should().Be("Pay");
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
		Answer(SpotDecision.CantVerify(SpotDecision.OfflineDetail));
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
		verdicts.VerdictOf(place)!.Text.Should().Be("Pay");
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
