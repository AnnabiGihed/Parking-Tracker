using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Authentication.Sessions;
using ParkingTracker.AdminWeb.Features.Authentication.Tokens;
using ParkingTracker.Contracts.Features.Sessions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Tests.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="AdminTokenBroker"/>: the token is reused until shortly before it expires, a refresh happens once
///              even when two callers need it, a refused refresh ends the session and an unreachable API does not.
/// </summary>
public sealed class AdminTokenBrokerTests
{
	#region Fields
	/// <summary>
	/// The clock the store and the broker read.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The substitute for the session endpoints of the API.
	/// </summary>
	private readonly ISessionApi api = Substitute.For<ISessionApi>();

	/// <summary>
	/// The store that holds the session of the test.
	/// </summary>
	private readonly AdminSessionStore store;

	/// <summary>
	/// The broker under test.
	/// </summary>
	private readonly AdminTokenBroker broker;

	/// <summary>
	/// The identifier of the session of the test.
	/// </summary>
	private readonly string sessionId;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminTokenBrokerTests"/> class.
	/// </summary>
	public AdminTokenBrokerTests()
	{
		store = new AdminSessionStore(clock);
		broker = new AdminTokenBroker(store, api, clock);
		sessionId = store.Create(new SessionResponse("access-1", clock.GetUtcNow().AddMinutes(15), "refresh-1"));
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that a token that is not near its end is returned without a call to the API.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessToken_FarFromExpiry_ShouldNotRefresh()
	{
		var result = await broker.GetAccessTokenAsync(sessionId, "203.0.113.5", CancellationToken.None);

		result.Value.Should().Be("access-1");
		await api.DidNotReceiveWithAnyArgs().RefreshAsync(default!, default, default);
	}

	/// <summary>
	/// Verifies that a token within thirty seconds of its end is renewed with the refresh token, for the visitor's address, and that the
	/// new tokens replace the old ones.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessToken_NearExpiry_ShouldRefreshAndKeepTheNewTokens()
	{
		api.RefreshAsync("refresh-1", "203.0.113.5", Arg.Any<CancellationToken>()).Returns(Result.Success(new SessionResponse("access-2", clock.GetUtcNow().AddMinutes(30), "refresh-2")));
		clock.Advance(TimeSpan.FromMinutes(14) + TimeSpan.FromSeconds(31));

		var result = await broker.GetAccessTokenAsync(sessionId, "203.0.113.5", CancellationToken.None);

		result.Value.Should().Be("access-2");
		store.TryGet(sessionId, out var session).Should().BeTrue();
		session!.Tokens.RefreshToken.Should().Be("refresh-2");
	}

	/// <summary>
	/// Verifies that two callers who need a new token at the same time cause one refresh, because a reused refresh token would revoke the
	/// whole family.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessToken_TwoConcurrentCallers_ShouldRefreshOnce()
	{
		var release = new TaskCompletionSource<Result<SessionResponse>>(TaskCreationOptions.RunContinuationsAsynchronously);
		api.RefreshAsync("refresh-1", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(_ => release.Task);
		clock.Advance(TimeSpan.FromMinutes(15));

		var first = broker.GetAccessTokenAsync(sessionId, null, CancellationToken.None);
		var second = broker.GetAccessTokenAsync(sessionId, null, CancellationToken.None);
		release.SetResult(Result.Success(new SessionResponse("access-2", clock.GetUtcNow().AddMinutes(15), "refresh-2")));
		var results = await Task.WhenAll(first, second);

		results.Select(result => result.Value).Should().AllBe("access-2");
		await api.Received(1).RefreshAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a refresh goes on when the page that needed it is closed: the caller stops waiting at once, and the new tokens still
	/// reach the session, because the API has already spent the old refresh token.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessToken_CallerCancelledDuringTheRefresh_ShouldStillKeepTheNewTokens()
	{
		var release = new TaskCompletionSource<Result<SessionResponse>>(TaskCreationOptions.RunContinuationsAsynchronously);
		api.RefreshAsync("refresh-1", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(call => release.Task.WaitAsync(call.Arg<CancellationToken>()));
		clock.Advance(TimeSpan.FromMinutes(15));
		using var page = new CancellationTokenSource();

		var closed = broker.GetAccessTokenAsync(sessionId, null, page.Token);
		await page.CancelAsync();
		var waiting = () => closed;
		await waiting.Should().ThrowAsync<OperationCanceledException>();
		release.SetResult(Result.Success(new SessionResponse("access-2", clock.GetUtcNow().AddMinutes(15), "refresh-2")));
		var next = await broker.GetAccessTokenAsync(sessionId, null, CancellationToken.None);

		next.Value.Should().Be("access-2");
		await api.Received(1).RefreshAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the API refusing the refresh ends the session in the store and signs the caller out.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessToken_RefreshRefused_ShouldEndTheSession()
	{
		api.RefreshAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(AdminApiErrors.Failure<SessionResponse>(AdminApiErrors.Refused()));
		clock.Advance(TimeSpan.FromMinutes(15));

		var result = await broker.GetAccessTokenAsync(sessionId, null, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(AdminApiErrors.SignedOutCode);
		store.TryGet(sessionId, out _).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an API that does not answer keeps the session, so a later request can try again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessToken_ApiUnreachable_ShouldKeepTheSession()
	{
		api.RefreshAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(AdminApiErrors.Failure<SessionResponse>(AdminApiErrors.Unavailable()));
		clock.Advance(TimeSpan.FromMinutes(15));

		var result = await broker.GetAccessTokenAsync(sessionId, null, CancellationToken.None);

		result.Error.Code.Should().Be(AdminApiErrors.UnavailableCode);
		store.TryGet(sessionId, out _).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a refresh the API could not save (409) or limited (429) keeps the session, because the refresh token is still
	/// valid, and that the next call succeeds with it.
	/// </summary>
	/// <param name="code">The error code of the failed refresh.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(AdminApiErrors.ConflictCode)]
	[InlineData(AdminApiErrors.TooManyRequestsCode)]
	public async Task GetAccessToken_RefreshFailedWithoutRefusal_ShouldKeepTheSessionAndRetry(string code)
	{
		api.RefreshAsync("refresh-1", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(
			AdminApiErrors.Failure<SessionResponse>(new Error(code, "The refresh failed.")),
			Result.Success(new SessionResponse("access-2", clock.GetUtcNow().AddMinutes(30), "refresh-2")));
		clock.Advance(TimeSpan.FromMinutes(15));

		var failed = await broker.GetAccessTokenAsync(sessionId, null, CancellationToken.None);
		var retried = await broker.GetAccessTokenAsync(sessionId, null, CancellationToken.None);

		failed.Error.Code.Should().Be(AdminApiErrors.UnavailableCode);
		retried.Value.Should().Be("access-2");
	}

	/// <summary>
	/// Verifies that a token the API rejected is renewed even though its clock time has not come, and that a caller who rejected an
	/// older token gets the renewed one without a second refresh.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAfterRejection_ShouldRenewOnceForAStaleToken()
	{
		api.RefreshAsync("refresh-1", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new SessionResponse("access-2", clock.GetUtcNow().AddMinutes(15), "refresh-2")));

		var first = await broker.RefreshAfterRejectionAsync(sessionId, "access-1", null, CancellationToken.None);
		var second = await broker.RefreshAfterRejectionAsync(sessionId, "access-1", null, CancellationToken.None);

		first.Value.Should().Be("access-2");
		second.Value.Should().Be("access-2");
		await api.Received(1).RefreshAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a session that is no longer in the store is answered as signed out, without any call to the API.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessToken_UnknownSession_ShouldBeSignedOut()
	{
		var result = await broker.GetAccessTokenAsync("unknown", null, CancellationToken.None);

		result.Error.Code.Should().Be(AdminApiErrors.SignedOutCode);
		await api.DidNotReceiveWithAnyArgs().RefreshAsync(default!, default, default);
	}
	#endregion
}
