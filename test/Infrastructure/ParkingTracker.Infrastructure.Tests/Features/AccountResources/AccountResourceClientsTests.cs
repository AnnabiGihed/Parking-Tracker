using System.Net;
using System.Net.Http.Headers;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Infrastructure.Features.AccountResources;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests the HTTP rules that the clients of the account resources follow (ADR-0043): the strong entity tag as the revision, 304 for a
///              matching <c>If-None-Match</c>, the preconditions of a write, and the mapping of 404, 412, 409, 428 and a failed call.
/// </summary>
public sealed class AccountResourceClientsTests
{
	#region Constants
	/// <summary>
	/// The body of a card.
	/// </summary>
	private const string CardBody = """{"municipality":"ixelles","sector":null,"validFrom":"2026-01-01","validTo":"2026-12-31","tolerances":[],"mailles":["A1"],"lims":[],"number":"B012-345-678","plate":"1-ABC-123"}""";

	/// <summary>
	/// The card that the tests write.
	/// </summary>
	private static readonly CardDocument Card = new("ixelles", null, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), [], ["A1"], [], "B012-345-678", "1-ABC-123");
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds a client over a stub that answers each request.
	/// </summary>
	/// <param name="respond">Answers each request.</param>
	/// <param name="requests">Collects the requests that were sent.</param>
	/// <returns>The client.</returns>
	private static CardClient Create(Func<HttpRequestMessage, HttpResponseMessage> respond, List<HttpRequestMessage>? requests = null)
	{
		var handler = new StubHttpMessageHandler((request, _) =>
		{
			requests?.Add(request);
			return Task.FromResult(respond(request));
		});
		return new CardClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") });
	}

	/// <summary>
	/// Builds an answer with a body and a strong entity tag.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="body">The JSON body.</param>
	/// <param name="revision">The revision of the entity tag, or <see langword="null"/> for none.</param>
	/// <returns>The answer.</returns>
	private static HttpResponseMessage Answer(HttpStatusCode status, string body, long? revision = null)
	{
		var response = StubHttpMessageHandler.Text(status, body);
		if (revision is { } value)
		{
			response.Headers.ETag = new EntityTagHeaderValue($"\"{value}\"");
		}

		return response;
	}
	#endregion

	#region Read Tests
	/// <summary>
	/// Verifies that a 200 gives the document and the revision of its entity tag, and that nothing is sent as <c>If-None-Match</c> without a revision.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetAsync_Ok_ShouldReadTheDocumentAndTheRevision()
	{
		var sent = new List<HttpRequestMessage>();
		var client = Create(_ => Answer(HttpStatusCode.OK, CardBody, 7), sent);

		var result = await client.GetAsync(null);

		result.Value.Outcome.Should().Be(ResourceReadOutcome.Found);
		result.Value.Revision.Should().Be(7);
		result.Value.Document!.Number.Should().Be("B012-345-678");
		sent.Single().RequestUri!.AbsolutePath.Should().Be("/api/v1/me/card");
		sent.Single().Headers.IfNoneMatch.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the revision the phone holds is sent as the strong entity tag and that a 304 answers "not modified".
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetAsync_MatchingRevision_ShouldSendTheEntityTagAndReadNotModified()
	{
		var sent = new List<HttpRequestMessage>();
		var client = Create(_ => new HttpResponseMessage(HttpStatusCode.NotModified), sent);

		var result = await client.GetAsync(7);

		result.Value.Outcome.Should().Be(ResourceReadOutcome.NotModified);
		sent.Single().Headers.IfNoneMatch.Single().Tag.Should().Be("\"7\"");
		sent.Single().Headers.IfNoneMatch.Single().IsWeak.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a 404 is "no such resource", not a failure.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetAsync_NotFound_ShouldReadNone()
	{
		var client = Create(_ => Answer(HttpStatusCode.NotFound, "{}"));

		var result = await client.GetAsync(null);

		result.Value.Outcome.Should().Be(ResourceReadOutcome.NotFound);
	}

	/// <summary>
	/// Verifies that an answer without an entity tag, a 401, a 5xx and a lost connection are failures with their own codes.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetAsync_NoTagUnauthorizedServerErrorAndNetworkLoss_ShouldFailWithTheAccountErrors()
	{
		(await Create(_ => Answer(HttpStatusCode.OK, CardBody)).GetAsync(null)).Error.Code.Should().Be(AccountErrors.ServerCode);
		(await Create(_ => Answer(HttpStatusCode.Unauthorized, "{}")).GetAsync(null)).Error.Code.Should().Be(AccountErrors.NotSignedInCode);
		(await Create(_ => Answer(HttpStatusCode.ServiceUnavailable, "{}")).GetAsync(null)).Error.Code.Should().Be(AccountErrors.ServerCode);
		(await Create(_ => throw new HttpRequestException("down")).GetAsync(null)).Error.Code.Should().Be(AccountErrors.NetworkCode);
	}
	#endregion

	#region Write Tests
	/// <summary>
	/// Verifies that a replace carries <c>If-Match</c> with the revision and returns the new revision.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task PutAsync_WithRevision_ShouldSendIfMatchAndReadTheNewRevision()
	{
		var sent = new List<HttpRequestMessage>();
		var client = Create(_ => Answer(HttpStatusCode.OK, """{"revision":8}""", 8), sent);

		var result = await client.PutAsync(Card, 7);

		result.Value.IsSaved.Should().BeTrue();
		result.Value.Revision.Should().Be(8);
		sent.Single().Method.Should().Be(HttpMethod.Put);
		sent.Single().Headers.IfMatch.Single().Tag.Should().Be("\"7\"");
		sent.Single().Headers.IfNoneMatch.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a create carries <c>If-None-Match: *</c> and no <c>If-Match</c>.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task PutAsync_WithoutRevision_ShouldSendIfNoneMatchStar()
	{
		var sent = new List<HttpRequestMessage>();
		var client = Create(_ => Answer(HttpStatusCode.OK, """{"revision":1}""", 1), sent);

		_ = await client.PutAsync(Card, null);

		sent.Single().Headers.IfNoneMatch.Single().Should().Be(EntityTagHeaderValue.Any);
		sent.Single().Headers.IfMatch.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies how the refusals of a write are told apart: stale, moved, and rejected for good.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <param name="outcome">The outcome the client reports.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(HttpStatusCode.PreconditionFailed, ResourceWriteOutcome.Stale)]
	[InlineData(HttpStatusCode.Conflict, ResourceWriteOutcome.Moved)]
	[InlineData(HttpStatusCode.BadRequest, ResourceWriteOutcome.Rejected)]
	[InlineData(HttpStatusCode.RequestEntityTooLarge, ResourceWriteOutcome.Rejected)]
	[InlineData(HttpStatusCode.PreconditionRequired, ResourceWriteOutcome.Rejected)]
	public async Task PutAsync_Refusal_ShouldReportTheOutcome(HttpStatusCode status, ResourceWriteOutcome outcome)
	{
		var client = Create(_ => Answer(status, "{}"));

		var result = await client.PutAsync(Card, 1);

		result.Value.Outcome.Should().Be(outcome);
		result.Value.IsSaved.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a transient failure of a write (5xx, 429, lost connection) is a failure, never an outcome that would count as saved or rejected.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	public async Task PutAsync_TransientFailure_ShouldFail(HttpStatusCode status)
	{
		var client = Create(_ => Answer(status, "{}"));

		var result = await client.PutAsync(Card, 1);

		result.IsFailure.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a delete carries <c>If-Match</c> and that a 204 is saved.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task DeleteAsync_NoContent_ShouldBeSavedWithTheRevisionInIfMatch()
	{
		var sent = new List<HttpRequestMessage>();
		var client = Create(_ => new HttpResponseMessage(HttpStatusCode.NoContent), sent);

		var result = await client.DeleteAsync(3);

		result.Value.IsSaved.Should().BeTrue();
		sent.Single().Method.Should().Be(HttpMethod.Delete);
		sent.Single().Headers.IfMatch.Single().Tag.Should().Be("\"3\"");
	}
	#endregion

	#region Session And Places Tests
	/// <summary>
	/// Verifies that the timer routes carry the revision of the session and that a missing session is rejected with 404.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ParkingSessionClient_Timer_ShouldUseTheTimerRoutesWithTheRevision()
	{
		var sent = new List<HttpRequestMessage>();
		var handler = new StubHttpMessageHandler((request, _) =>
		{
			sent.Add(request);
			return Task.FromResult(request.Method == HttpMethod.Put ? Answer(HttpStatusCode.OK, """{"revision":4}""", 4) : Answer(HttpStatusCode.NotFound, "{}"));
		});
		var client = new ParkingSessionClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") });

		var put = await client.PutTimerAsync(new TimerDocument(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero), 60), 3);
		var delete = await client.DeleteTimerAsync(4);

		put.Value.Revision.Should().Be(4);
		delete.Value.Outcome.Should().Be(ResourceWriteOutcome.Rejected);
		sent.Select(request => request.RequestUri!.AbsolutePath).Should().OnlyContain(path => path == "/api/v1/me/parking-session/timer");
		sent.SelectMany(request => request.Headers.IfMatch).Select(tag => tag.Tag).Should().Equal("\"3\"", "\"4\"");
	}

	/// <summary>
	/// Verifies that adding a favourite reads the id that the server created and that every command carries the revision.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task PlacesClient_AddFavourite_ShouldReadTheCreatedIdAndSendTheRevision()
	{
		var id = Guid.NewGuid();
		var sent = new List<HttpRequestMessage>();
		var handler = new StubHttpMessageHandler((request, _) =>
		{
			sent.Add(request);
			return Task.FromResult(Answer(HttpStatusCode.Created, $$"""{"id":"{{id}}","revision":2}""", 2));
		});
		var client = new PlacesClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") });

		var result = await client.AddFavouriteAsync(new PlaceDocument("Gym", 50.84, 4.35, null), 1);
		_ = await client.RemoveFavouriteAsync(id, 2);
		_ = await client.SetShortcutAsync(isHome: false, new PlaceDocument(null, 50.84, 4.35, null), 0);

		result.Value.CreatedId.Should().Be(id);
		result.Value.Revision.Should().Be(2);
		sent.Select(request => $"{request.Method} {request.RequestUri!.AbsolutePath}").Should().Equal(
			"POST /api/v1/me/places/favourites",
			$"DELETE /api/v1/me/places/favourites/{id}",
			"PUT /api/v1/me/places/work");
		sent.SelectMany(request => request.Headers.IfMatch).Select(tag => tag.Tag).Should().Equal("\"1\"", "\"2\"", "\"0\"");
	}
	#endregion
}
