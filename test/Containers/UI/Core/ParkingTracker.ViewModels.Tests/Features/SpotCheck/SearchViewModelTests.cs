using NSubstitute;
using ParkingTracker.Application.Features.AddressSearch.Queries.SearchAddress;
using ParkingTracker.Application.Features.AddressSearch.Queries.SuggestAddresses;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.AddressSearch.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.SpotCheck;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="SearchViewModel"/>: one found address moves the map close, drops the pin and checks it,
///              several matches open a list that a pick, a change of the text or a close ends, an address that was not found and a
///              failed search are told to the user in the toast, and an empty text sends nothing.
/// </summary>
public sealed class SearchViewModelTests
{
	#region Submit Tests
	/// <summary>
	/// Verifies that one found address moves the map close, drops the pin and checks it, without opening the list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_OneMatch_ShouldZoomDropThePinAndCheck()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var match = new AddressMatch(new GeoPoint(50.8503, 4.3517), "Grand-Place");
		AnswerMatches(ui, match);
		MapViewRequest? view = null;
		ui.Spot.ViewRequested += (_, e) => view = e.Value;
		ui.Search.Text = "  Grand-Place ";

		await ui.Search.SubmitAsync();

		view.Should().Be(new MapViewRequest(match.Point, 18));
		ui.Spot.Pin.Should().Be(match.Point);
		ui.Search.IsListOpen.Should().BeFalse();
		await ui.Sender.Received(1).Send(Arg.Is<SearchAddressQuery>(q => q.Text == "Grand-Place"), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that several matches open the list and show nothing on the map yet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_SeveralMatches_ShouldOpenTheListAndShowNothingYet()
	{
		using var ui = new UiFixture();
		var first = new AddressMatch(new GeoPoint(50.85, 4.35), "Rue de la Loi, Bruxelles", "Rue de la Loi", "1000 Bruxelles");
		var second = new AddressMatch(new GeoPoint(50.84, 4.38), "Rue de la Loi, Etterbeek", "Rue de la Loi", "1040 Etterbeek");
		AnswerMatches(ui, first, second);
		var changes = 0;
		ui.Search.Changed += (_, _) => changes++;
		ui.Search.Text = "Rue de la Loi";

		await ui.Search.SubmitAsync();

		ui.Search.IsListOpen.Should().BeTrue();
		ui.Search.Matches.Should().Equal(first, second);
		ui.Spot.Pin.Should().BeNull();
		changes.Should().BeGreaterThan(0);
		await ui.Sender.Received(1).Send(Arg.Is<SearchAddressQuery>(q => q.Limit == SearchAddressQuery.DefaultLimit), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that no match tells the user and opens no list, also after a list was open.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_NoMatch_ShouldTellTheUserAndCloseTheList()
	{
		using var ui = new UiFixture();
		AnswerMatches(ui, new AddressMatch(new GeoPoint(1, 1), "A"), new AddressMatch(new GeoPoint(2, 2), "B"));
		ui.Search.Text = "x";
		await ui.Search.SubmitAsync();
		AnswerMatches(ui);

		await ui.Search.SubmitAsync();

		ui.Search.IsListOpen.Should().BeFalse();
		ui.Toast.Message.Should().Be("Address not found.");
		ui.Spot.Pin.Should().BeNull();
	}

	/// <summary>
	/// Verifies the message for a search that failed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_Failed_ShouldTellTheUser()
	{
		using var ui = new UiFixture();
		ui.Search.Text = "zzz";
		ui.Sender.Send(Arg.Any<SearchAddressQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SearchAddressResponse>(new Error("Nominatim.Timeout", "address search timed out")));

		await ui.Search.SubmitAsync();

		ui.Toast.Message.Should().Be("Search failed — check your connection.");
		ui.Spot.Pin.Should().BeNull();
		ui.Search.IsListOpen.Should().BeFalse();
	}
	#endregion

	#region Late Answer Tests
	/// <summary>
	/// Verifies that an answer that arrives after the user did something else is dropped: the pin stays away, no list opens and nothing is
	/// told, whatever the answer is.
	/// </summary>
	/// <param name="newerAction">What the user did while the search was running.</param>
	/// <param name="matchCount">How many addresses the late answer holds.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("text", 1)]
	[InlineData("text", 2)]
	[InlineData("text", 0)]
	[InlineData("close", 1)]
	[InlineData("close", 2)]
	[InlineData("dispose", 1)]
	public async Task Submit_AnsweredAfterANewerAction_ShouldChangeNothing(string newerAction, int matchCount)
	{
		using var ui = new UiFixture();
		var answer = AnswerLater(ui, "first");
		ui.Search.Text = "first";
		var searching = ui.Search.SubmitAsync();

		Act(ui, newerAction);
		answer.SetResult(Found(matchCount));
		await searching;

		ui.Spot.Pin.Should().BeNull();
		ui.Search.IsListOpen.Should().BeFalse();
		ui.Toast.Message.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a search that fails, or is cancelled, after the user did something else says nothing.
	/// </summary>
	/// <param name="isCancelled">Whether the request ends as cancelled instead of failed.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Submit_EndedWithoutAnAnswerAfterANewerAction_ShouldSayNothing(bool isCancelled)
	{
		using var ui = new UiFixture();
		var answer = AnswerLater(ui, "first");
		ui.Search.Text = "first";
		var searching = ui.Search.SubmitAsync();

		ui.Search.Text = "second";
		if (isCancelled)
		{
			answer.SetCanceled();
		}
		else
		{
			answer.SetResult(Result.Failure<SearchAddressResponse>(new Error("Nominatim.Timeout", "address search timed out")));
		}

		await searching;

		ui.Toast.Message.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an answer that arrives after the pin was dropped elsewhere leaves the pin there.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_AnsweredAfterThePinMoved_ShouldKeepThePin()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var answer = AnswerLater(ui, "first");
		ui.Search.Text = "first";
		var searching = ui.Search.SubmitAsync();

		var chosen = new GeoPoint(50.86, 4.36);
		await ui.Spot.HandlePinMovedAsync(chosen);
		answer.SetResult(Found(1));
		await searching;

		ui.Spot.Pin.Should().Be(chosen);
	}

	/// <summary>
	/// Verifies that a tap on the map while the found address waits for the tracker to stop keeps the tapped place.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_MapTappedWhileTheTrackerStops_ShouldKeepTheTappedPlace()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();
		var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		ui.Tracker.StopAsync(Arg.Any<CancellationToken>()).Returns(stopped.Task);
		var answer = AnswerLater(ui, "first");
		ui.Search.Text = "first";
		answer.SetResult(Found(1));
		var searching = ui.Search.SubmitAsync();

		var tapped = new GeoPoint(50.86, 4.36);
		await ui.Spot.HandleMapClickAsync(tapped);
		stopped.SetResult();
		await searching;

		ui.Spot.Pin.Should().Be(tapped);
	}

	/// <summary>
	/// Verifies that a search the user moved on from cancels its request to the search service.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_Superseded_ShouldCancelTheRequest()
	{
		using var ui = new UiFixture();
		var requestToken = CancellationToken.None;
		ui.Sender.Send(Arg.Any<SearchAddressQuery>(), Arg.Any<CancellationToken>()).Returns(async call =>
		{
			requestToken = call.Arg<CancellationToken>();
			await Task.Delay(Timeout.InfiniteTimeSpan, requestToken).ConfigureAwait(false);
			return Found(1);
		});
		ui.Search.Text = "first";
		var searching = ui.Search.SubmitAsync();

		ui.Search.CloseList();
		await searching;

		requestToken.IsCancellationRequested.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the result of the second search stays when the first search answers last.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_AnsweredOutOfOrder_ShouldKeepTheNewestResult()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var first = AnswerLater(ui, "first");
		var second = AnswerLater(ui, "second");
		ui.Search.Text = "first";
		var searchingFirst = ui.Search.SubmitAsync();
		ui.Search.Text = "second";
		var searchingSecond = ui.Search.SubmitAsync();

		var newest = new GeoPoint(50.86, 4.36);
		second.SetResult(Result.Success(new SearchAddressResponse([new AddressMatch(newest, "Second")])));
		await searchingSecond;
		first.SetResult(Found(1));
		await searchingFirst;

		ui.Spot.Pin.Should().Be(newest);
	}
	#endregion

	#region List Tests
	/// <summary>
	/// Verifies that picking a match shows it on the map and closes the list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Pick_Match_ShouldShowItAndCloseTheList()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var picked = new AddressMatch(new GeoPoint(50.84, 4.38), "B");
		AnswerMatches(ui, new AddressMatch(new GeoPoint(50.85, 4.35), "A"), picked);
		MapViewRequest? view = null;
		ui.Spot.ViewRequested += (_, e) => view = e.Value;
		ui.Search.Text = "x";
		await ui.Search.SubmitAsync();

		await ui.Search.PickAsync(picked);

		ui.Search.IsListOpen.Should().BeFalse();
		ui.Search.Matches.Should().BeEmpty();
		view.Should().Be(new MapViewRequest(picked.Point, 18));
		ui.Spot.Pin.Should().Be(picked.Point);
	}

	/// <summary>
	/// Verifies that a change of the text and a close asked by the back button or a tap on the map close the list, and that writing
	/// the same text again does not.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task List_TextChangedOrClosed_ShouldClose()
	{
		using var ui = new UiFixture();
		AnswerMatches(ui, new AddressMatch(new GeoPoint(1, 1), "A"), new AddressMatch(new GeoPoint(2, 2), "B"));
		ui.Search.Text = "x";
		await ui.Search.SubmitAsync();
		ui.Search.Text = "x";
		ui.Search.IsListOpen.Should().BeTrue();

		ui.Search.Text = "xy";
		ui.Search.IsListOpen.Should().BeFalse();

		await ui.Search.SubmitAsync();
		ui.Search.IsListOpen.Should().BeTrue();
		ui.Search.CloseList();
		ui.Search.IsListOpen.Should().BeFalse();
	}
	#endregion

	#region Empty Text Tests
	/// <summary>
	/// Verifies that a blank text sends no search.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_BlankText_ShouldSendNothing()
	{
		using var ui = new UiFixture();
		ui.Search.Text = "   ";

		await ui.Search.SubmitAsync();

		await ui.Sender.DidNotReceive().Send(Arg.Any<SearchAddressQuery>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Suggestion Tests
	/// <summary>
	/// Verifies that two quick changes of the text make one request, for the last text, after 300 ms, and that the list opens with the matches.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Text_TwoQuickChanges_ShouldAskOnceForTheLastText()
	{
		using var ui = new UiFixture();
		var first = new AddressMatch(new GeoPoint(50.85, 4.35), "Rue Neuve 1", "Rue Neuve 1", "1000 Bruxelles");
		AnswerSuggestions(ui, first);

		ui.Search.Text = "Rue";
		ui.Clock.Advance(TimeSpan.FromMilliseconds(100));
		ui.Search.Text = "Rue N";
		ui.Clock.Advance(TimeSpan.FromMilliseconds(299));
		await ui.Sender.DidNotReceive().Send(Arg.Any<SuggestAddressesQuery>(), Arg.Any<CancellationToken>());
		ui.Clock.Advance(TimeSpan.FromMilliseconds(1));

		await ui.Sender.Received(1).Send(Arg.Any<SuggestAddressesQuery>(), Arg.Any<CancellationToken>());
		await ui.Sender.Received(1).Send(Arg.Is<SuggestAddressesQuery>(q => q.Text == "Rue N"), Arg.Any<CancellationToken>());
		ui.Search.IsListOpen.Should().BeTrue();
		ui.Search.Matches.Should().Equal(first);
	}

	/// <summary>
	/// Verifies that a text under three trimmed characters sends no request, also when it shortens a text that was waiting.
	/// </summary>
	/// <param name="typed">The texts typed one after the other.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("Ru")]
	[InlineData("  Ru  ")]
	[InlineData("Rue|Ru")]
	public async Task Text_UnderThreeCharacters_ShouldSendNoRequest(string typed)
	{
		using var ui = new UiFixture();
		AnswerSuggestions(ui, new AddressMatch(new GeoPoint(1, 1), "A"));

		foreach (var text in typed.Split('|'))
		{
			ui.Search.Text = text;
		}

		ui.Clock.Advance(TimeSpan.FromSeconds(2));

		await ui.Sender.DidNotReceive().Send(Arg.Any<SuggestAddressesQuery>(), Arg.Any<CancellationToken>());
		ui.Search.IsListOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an answer that arrives after a submit is ignored.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Text_AnswerAfterSubmit_ShouldBeIgnored()
	{
		using var ui = new UiFixture();
		var late = new TaskCompletionSource<Result<SuggestAddressesResponse>>();
		ui.Sender.Send(Arg.Any<SuggestAddressesQuery>(), Arg.Any<CancellationToken>()).Returns(late.Task);
		var found = new AddressMatch(new GeoPoint(50.8503, 4.3517), "Grand-Place");
		AnswerMatches(ui, found);
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		ui.Search.Text = "Grand";
		ui.Clock.Advance(TimeSpan.FromMilliseconds(300));

		await ui.Search.SubmitAsync();
		late.SetResult(Result.Success(new SuggestAddressesResponse([new AddressMatch(new GeoPoint(1, 1), "Late")])));

		ui.Search.IsListOpen.Should().BeFalse();
		ui.Search.Matches.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failed suggestion request says nothing and opens no list.
	/// </summary>
	[Fact]
	public void Text_SuggestionFails_ShouldStaySilent()
	{
		using var ui = new UiFixture();
		ui.Sender.Send(Arg.Any<SuggestAddressesQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Failure<SuggestAddressesResponse>(new Error("Photon.Timeout", "address suggestions timed out")));

		ui.Search.Text = "Grand";
		ui.Clock.Advance(TimeSpan.FromMilliseconds(300));

		ui.Toast.Message.Should().BeEmpty();
		ui.Search.IsListOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that picking a suggestion shows it on the map like a pick from a search.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PickAsync_Suggestion_ShouldDropThePinAndCloseTheList()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var picked = new AddressMatch(new GeoPoint(50.85, 4.35), "Rue Neuve 1");
		AnswerSuggestions(ui, picked, new AddressMatch(new GeoPoint(1, 1), "Other"));
		ui.Search.Text = "Rue Neuve";
		ui.Clock.Advance(TimeSpan.FromMilliseconds(300));

		await ui.Search.PickAsync(picked);

		ui.Spot.Pin.Should().Be(picked.Point);
		ui.Search.IsListOpen.Should().BeFalse();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes the address suggestions answer with matches.
	/// </summary>
	/// <param name="ui">The fixture that holds the sender.</param>
	/// <param name="matches">The matches to answer with.</param>
	private static void AnswerSuggestions(UiFixture ui, params AddressMatch[] matches)
	{
		ui.Sender.Send(Arg.Any<SuggestAddressesQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new SuggestAddressesResponse(matches)));
	}

	/// <summary>
	/// Makes the address search answer with matches.
	/// </summary>
	/// <param name="ui">The fixture that holds the sender.</param>
	/// <param name="matches">The matches to answer with.</param>
	private static void AnswerMatches(UiFixture ui, params AddressMatch[] matches)
	{
		ui.Sender.Send(Arg.Any<SearchAddressQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new SearchAddressResponse(matches)));
	}

	/// <summary>
	/// Does what the user did while the search was running.
	/// </summary>
	/// <param name="ui">The fixture.</param>
	/// <param name="action">The name of the action.</param>
	/// <exception cref="ArgumentOutOfRangeException">The action is unknown.</exception>
	private static void Act(UiFixture ui, string action)
	{
		switch (action)
		{
			case "text":
				ui.Search.Text = "second";
				break;
			case "close":
				ui.Search.CloseList();
				break;
			case "dispose":
				ui.Search.Dispose();
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(action), action, "The action is unknown.");
		}
	}

	/// <summary>
	/// Makes the search for a text wait until the test answers it.
	/// </summary>
	/// <param name="ui">The fixture.</param>
	/// <param name="text">The text that is searched.</param>
	/// <returns>The source that completes the search.</returns>
	private static TaskCompletionSource<Result<SearchAddressResponse>> AnswerLater(UiFixture ui, string text)
	{
		var answer = new TaskCompletionSource<Result<SearchAddressResponse>>(TaskCreationOptions.RunContinuationsAsynchronously);
		ui.Sender.Send(Arg.Is<SearchAddressQuery>(query => query.Text == text), Arg.Any<CancellationToken>()).Returns(_ => answer.Task);
		return answer;
	}

	/// <summary>
	/// Builds an answer with a number of addresses.
	/// </summary>
	/// <param name="count">How many addresses.</param>
	/// <returns>The answer.</returns>
	private static Result<SearchAddressResponse> Found(int count) =>
		Result.Success(new SearchAddressResponse([.. Enumerable.Range(1, count).Select(number => new AddressMatch(new GeoPoint(50.8 + (number / 100d), 4.35), $"Match {number}"))]));
	#endregion
}
