using System.Net;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Infrastructure.Features.Accounts;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Tests.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of <see cref="PreferencesClient"/> against a stub of the API (ADR-0044): a read answers the language or null when the account
///              chose none; a write sends the language as JSON to the route and reads 204 as stored and 400 as refused; a missing session, a
///              network failure, a timeout, a server fault and an unreadable body are failed results with their own codes.
/// </summary>
public sealed class PreferencesClientTests
{
	#region Test Infrastructure
	/// <summary>
	/// Builds the client over a stub of the API.
	/// </summary>
	/// <param name="respond">Answers a request.</param>
	/// <param name="handler">The stub, so that a test can read the requests.</param>
	/// <returns>The client.</returns>
	private static PreferencesClient Create(Func<HttpRequestMessage, HttpResponseMessage> respond, out StubHttpMessageHandler handler)
	{
		handler = new StubHttpMessageHandler((request, _) => Task.FromResult(respond(request)));
		return new PreferencesClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") });
	}

	/// <summary>
	/// Builds a client whose HTTP call throws.
	/// </summary>
	/// <param name="failure">The exception the call throws.</param>
	/// <returns>The client.</returns>
	private static PreferencesClient Throwing(Exception failure)
	{
		return new PreferencesClient(new HttpClient(new StubHttpMessageHandler((_, _) => throw failure)) { BaseAddress = new Uri("https://api.example.test/") });
	}
	#endregion

	#region Read Tests
	/// <summary>
	/// Verifies that a read asks the route and reads the language, or null when the account never chose one.
	/// </summary>
	/// <param name="body">The JSON the API answers.</param>
	/// <param name="expected">The language expected.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("""{"language":"nl"}""", "nl")]
	[InlineData("""{"language":null}""", null)]
	public async Task GetAsync_Ok_ShouldReadTheLanguage(string body, string? expected)
	{
		var client = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, body), out var handler);

		var result = await client.GetAsync();

		result.Value.Language.Should().Be(expected);
		handler.Requests.Should().Equal("GET https://api.example.test/api/v1/me/preferences");
	}

	/// <summary>
	/// Verifies that every other answer of a read is a failure with its own code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAsync_OtherAnswers_ShouldFailWithTheirOwnCode()
	{
		var unauthorized = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.Unauthorized, string.Empty), out _);
		var fault = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.InternalServerError, string.Empty), out _);
		var empty = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, "null"), out _);
		var garbage = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, "not json"), out _);

		(await unauthorized.GetAsync()).Error.Code.Should().Be(AccountErrors.NotSignedInCode);
		(await fault.GetAsync()).Error.Code.Should().Be(AccountErrors.ServerCode);
		(await empty.GetAsync()).Error.Code.Should().Be(AccountErrors.ServerCode);
		(await garbage.GetAsync()).Error.Code.Should().Be(AccountErrors.ServerCode);
	}

	/// <summary>
	/// Verifies that a network failure and a timeout are network failures, a lost session keeps its reason, and a cancel by the caller is not swallowed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAsync_NetworkFailureOrTimeout_ShouldFailAsNetwork()
	{
		using var source = new CancellationTokenSource();
		await source.CancelAsync();
		var timedOut = Throwing(new TaskCanceledException("timeout"));

		(await Throwing(new HttpRequestException("down")).GetAsync()).Error.Code.Should().Be(AccountErrors.NetworkCode);
		(await timedOut.GetAsync()).Error.Code.Should().Be(AccountErrors.NetworkCode);
		(await Throwing(new TokenRefreshException(AccountErrors.Server())).GetAsync()).Error.Code.Should().Be(AccountErrors.ServerCode);
		var cancelled = () => timedOut.GetAsync(source.Token);
		await cancelled.Should().ThrowAsync<OperationCanceledException>();
	}
	#endregion

	#region Write Tests
	/// <summary>
	/// Verifies that a write sends the language as JSON to the route and that 204 is a success.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveAsync_NoContent_ShouldSendTheLanguageAndSucceed()
	{
		string? body = null;
		var client = Create(request =>
		{
			body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
			return new HttpResponseMessage(HttpStatusCode.NoContent);
		}, out var handler);

		var result = await client.SaveAsync(new PreferencesDocument("fr"));

		result.IsSuccess.Should().BeTrue();
		handler.Requests.Should().Equal("PUT https://api.example.test/api/v1/me/preferences");
		body.Should().Be("""{"language":"fr","appearance":null,"navigationApp":null,"mapLayers":null,"shareAvailability":null,"availabilityNoticeVersion":null,"shareAvailabilitySince":null,"showAvailabilityLayer":null,"shareOccupiedSpace":null,"occupiedSpaceNoticeVersion":null,"shareOccupiedSpaceSince":null}""", "the fields that are null leave what the server stores as it is");
	}

	/// <summary>
	/// Verifies that each answer of a write other than 204 is a failure with its own code.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <param name="code">The code expected.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.BadRequest, AccountErrors.RefusedCode)]
	[InlineData(HttpStatusCode.Unauthorized, AccountErrors.NotSignedInCode)]
	[InlineData(HttpStatusCode.TooManyRequests, AccountErrors.ServerCode)]
	[InlineData(HttpStatusCode.InternalServerError, AccountErrors.ServerCode)]
	public async Task SaveAsync_OtherAnswers_ShouldFailWithTheirOwnCode(HttpStatusCode status, string code)
	{
		var client = Create(_ => new HttpResponseMessage(status), out _);

		var result = await client.SaveAsync(new PreferencesDocument("nl"));

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(code);
	}

	/// <summary>
	/// Verifies that a network failure and a timeout of a write are network failures, and that a missing document is rejected.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveAsync_NetworkFailureOrNullDocument_ShouldFailOrThrow()
	{
		(await Throwing(new HttpRequestException("down")).SaveAsync(new PreferencesDocument("en"))).Error.Code.Should().Be(AccountErrors.NetworkCode);
		(await Throwing(new TaskCanceledException("timeout")).SaveAsync(new PreferencesDocument("en"))).Error.Code.Should().Be(AccountErrors.NetworkCode);
		var noDocument = () => Throwing(new HttpRequestException("down")).SaveAsync(null!); // null on purpose: proves the guard clause rejects it

		await noDocument.Should().ThrowAsync<ArgumentNullException>();
	}

	/// <summary>
	/// Verifies that a missing HTTP client is rejected.
	/// </summary>
	[Fact]
	public void Constructor_NullClient_ShouldThrowArgumentNullException()
	{
		var act = () => new PreferencesClient(null!); // null on purpose: proves the guard clause rejects it

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
