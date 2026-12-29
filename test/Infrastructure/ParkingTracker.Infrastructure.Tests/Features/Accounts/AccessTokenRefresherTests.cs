using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.Sessions;
using ParkingTracker.Infrastructure.Features.Accounts;
using ParkingTracker.Infrastructure.Tests.Features.Accounts.TestDoubles;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of a refresh whose caller stops waiting: the refresh and the save run to their end, so the phone never keeps a refresh token
///              the server has already exchanged, while a sign-out or another sign-in still has the last word. The fake API treats a refresh
///              token as the real one does: it works once, and presenting it again is refused.
/// </summary>
public sealed class AccessTokenRefresherTests
{
	#region Test Infrastructure
	/// <summary>
	/// The moment every test starts at.
	/// </summary>
	private static readonly DateTimeOffset Start = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// Tokens whose access token ended a minute ago.
	/// </summary>
	private static readonly SessionTokens Expired = new("access-1", Start.AddMinutes(-1), "refresh-1");

	/// <summary>
	/// The longest a test waits for something that must happen, so that a defect fails the test instead of blocking the run.
	/// </summary>
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Holds the refresher over a fake token store, a fake clock and a fake API that exchanges <c>refresh-1</c> once and holds its
	///              answer back until the test lets it go.
	/// </summary>
	private sealed class Harness : IDisposable
	{
		#region Fields
		/// <summary>
		/// The service provider that holds the HTTP client.
		/// </summary>
		private readonly ServiceProvider provider;

		/// <summary>
		/// Completes when the API has exchanged the refresh token.
		/// </summary>
		private readonly TaskCompletionSource exchanged = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>
		/// Completes when the API may send its answer.
		/// </summary>
		private readonly TaskCompletionSource mayAnswer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>
		/// The number of refresh requests received.
		/// </summary>
		private int refreshes;
		#endregion

		#region Properties
		/// <summary>
		/// Gets the refresher under test.
		/// </summary>
		public AccessTokenRefresher Refresher { get; }

		/// <summary>
		/// Gets the fake token store.
		/// </summary>
		public InMemorySessionTokenStore Store { get; } = new();

		/// <summary>
		/// Gets the fake clock.
		/// </summary>
		public FakeTimeProvider Clock { get; } = new(Start);

		/// <summary>
		/// Gets the log of the refresher.
		/// </summary>
		public SignallingLogger Logger { get; } = new();

		/// <summary>
		/// Gets the number of refresh requests the API received.
		/// </summary>
		public int Refreshes => Volatile.Read(ref refreshes);
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Harness"/> class with an expired access token in the store.
		/// </summary>
		public Harness()
		{
			var services = new ServiceCollection();
			services.AddHttpClient(SessionApiClient.ClientName, client => client.BaseAddress = new Uri("https://api.test/"))
				.ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(AnswerRefreshAsync));
			provider = services.BuildServiceProvider(validateScopes: true);
			Refresher = new AccessTokenRefresher(provider.GetRequiredService<IHttpClientFactory>(), Store, Clock, Logger);
			Store.Seed(Expired);
		}
		#endregion

		#region Public Methods
		/// <summary>
		/// Waits until the API has exchanged the refresh token, after which the one on the phone no longer works.
		/// </summary>
		/// <returns>A task that completes when the token was exchanged.</returns>
		public Task WaitUntilExchangedAsync() => exchanged.Task.WaitAsync(Patience);

		/// <summary>
		/// Lets the API send its answer.
		/// </summary>
		public void LetTheApiAnswer() => mayAnswer.TrySetResult();
		#endregion

		#region IDisposable Implementation
		/// <inheritdoc />
		public void Dispose()
		{
			Refresher.Dispose();
			provider.Dispose();
		}
		#endregion

		#region Private Helpers
		/// <summary>
		/// Answers a refresh as the API does: the first use of a refresh token gives new tokens, any later use is refused.
		/// </summary>
		/// <param name="request">The request.</param>
		/// <param name="cancellationToken">Ends the wait when the phone drops the connection; the token stays exchanged.</param>
		/// <returns>A task with the answer.</returns>
		private async Task<HttpResponseMessage> AnswerRefreshAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			var body = await request.Content!.ReadFromJsonAsync<RefreshSessionRequest>(cancellationToken).ConfigureAwait(false);
			var isFirstUse = Interlocked.Increment(ref refreshes) == 1 && string.Equals(body?.RefreshToken, "refresh-1", StringComparison.Ordinal);
			if (!isFirstUse)
			{
				return new HttpResponseMessage(HttpStatusCode.Unauthorized);
			}

			exchanged.SetResult();
			await mayAnswer.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
			var answer = JsonSerializer.Serialize(new { accessToken = "access-2", accessTokenExpiresAt = Start.AddMinutes(15), refreshToken = "refresh-2" });
			return StubHttpMessageHandler.Text(HttpStatusCode.OK, answer);
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A logger that lets a test wait for the first failure written to it, because the refresher logs it when nobody waits.
	/// </summary>
	private sealed class SignallingLogger : ILogger<AccessTokenRefresher>
	{
		#region Fields
		/// <summary>
		/// Completes with the exception of the first entry.
		/// </summary>
		private readonly TaskCompletionSource<Exception?> firstFailure = new(TaskCreationOptions.RunContinuationsAsynchronously);
		#endregion

		#region Properties
		/// <summary>
		/// Gets a task with the exception of the first entry, or <see langword="null"/> when that entry had none.
		/// </summary>
		public Task<Exception?> FirstFailure => firstFailure.Task;
		#endregion

		#region ILogger Implementation
		/// <inheritdoc />
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
		{
			return null;
		}

		/// <inheritdoc />
		public bool IsEnabled(LogLevel logLevel) => true;

		/// <inheritdoc />
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			firstFailure.TrySetResult(exception);
		#endregion
	}

	/// <summary>
	/// Starts a request that needs a refresh and cancels it once the API has exchanged the refresh token.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>A task that completes when the request stopped waiting, while the API still holds its answer back.</returns>
	private static async Task CancelARequestDuringTheRefreshAsync(Harness harness)
	{
		using var request = new CancellationTokenSource();
		var waiting = harness.Refresher.GetAccessTokenAsync(harness.Refresher.SessionVersion, request.Token);
		await harness.WaitUntilExchangedAsync().ConfigureAwait(false);
		await request.CancelAsync().ConfigureAwait(false);
		var stopped = async () => await waiting.WaitAsync(Patience).ConfigureAwait(false);
		await stopped.Should().ThrowAsync<OperationCanceledException>("the caller must be able to stop waiting").ConfigureAwait(false);
	}
	#endregion

	#region Cancelled Caller Tests
	/// <summary>
	/// Verifies that a request that is cancelled after the server exchanged the refresh token does not sign the user out: it stops at once, its
	/// refresh still saves the new tokens, and the next request uses them without a second refresh.
	/// </summary>
	/// <param name="rejectedAccessToken">The access token the API refused, or <see langword="null"/> when the token had expired.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("access-1")]
	public async Task GetAccessTokenAsync_EarlierRequestCancelledDuringTheRefresh_ShouldUseTheTokensOfThatRefresh(string? rejectedAccessToken)
	{
		using var harness = new Harness();
		await CancelARequestDuringTheRefreshAsync(harness);

		var version = harness.Refresher.SessionVersion;
		var next = rejectedAccessToken is null
			? harness.Refresher.GetAccessTokenAsync(version, CancellationToken.None)
			: harness.Refresher.RefreshAfterRejectionAsync(version, rejectedAccessToken, CancellationToken.None);
		harness.LetTheApiAnswer();
		var result = await next.WaitAsync(Patience);

		result.IsSuccess.Should().BeTrue("the refresh of the cancelled request must have saved its tokens");
		result.Value.Should().Be("access-2");
		harness.Store.Current!.RefreshToken.Should().Be("refresh-2");
		harness.Store.Clears.Should().Be(0);
		harness.Refreshes.Should().Be(1);
	}

	/// <summary>
	/// Verifies that a request that is cancelled while the new tokens are being saved does not interrupt the save.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessTokenAsync_CancelledDuringTheSave_ShouldStillSaveTheTokens()
	{
		using var harness = new Harness();
		using var request = new CancellationTokenSource();
		harness.Store.BeforeSave = request.Cancel;
		harness.LetTheApiAnswer();

		var waiting = harness.Refresher.GetAccessTokenAsync(harness.Refresher.SessionVersion, request.Token);
		await Task.WhenAny(waiting).WaitAsync(Patience);
		var next = await harness.Refresher.GetAccessTokenAsync(harness.Refresher.SessionVersion, CancellationToken.None).WaitAsync(Patience);

		next.IsSuccess.Should().BeTrue();
		harness.Store.Current!.RefreshToken.Should().Be("refresh-2");
		harness.Refreshes.Should().Be(1);
	}

	/// <summary>
	/// Verifies that a request that is cancelled before its refresh began does not start one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessTokenAsync_CancelledBeforeTheRefresh_ShouldNotStartIt()
	{
		using var harness = new Harness();
		using var request = new CancellationTokenSource();
		harness.Store.BeforeRead = request.Cancel;

		var getting = async () => await harness.Refresher.GetAccessTokenAsync(harness.Refresher.SessionVersion, request.Token).ConfigureAwait(false);

		await getting.Should().ThrowAsync<OperationCanceledException>();
		harness.Refreshes.Should().Be(0);
		harness.Store.Current.Should().Be(Expired);
	}
	#endregion

	#region Abandoned Failure Tests
	/// <summary>
	/// Verifies that a save that fails after the request stopped waiting is logged and does not block the next caller.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessTokenAsync_SaveFailsAfterTheCallerLeft_ShouldLogItAndFreeTheSession()
	{
		using var harness = new Harness();
		var failure = new IOException("The secure storage cannot be written.");
		harness.Store.BeforeSave = () => throw failure;
		await CancelARequestDuringTheRefreshAsync(harness);

		var signingOut = harness.Refresher.ForgetSessionAsync(CancellationToken.None);
		harness.LetTheApiAnswer();
		await signingOut.WaitAsync(Patience);

		(await harness.Logger.FirstFailure.WaitAsync(Patience)).Should().BeSameAs(failure, "no caller is left to report it");
		harness.Store.Current.Should().BeNull();
	}
	#endregion

	#region Time Limit Tests
	/// <summary>
	/// Verifies that a refresh the API never answers ends at its own time limit as a network failure, keeps the tokens and lets a sign-out through.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAccessTokenAsync_ApiNeverAnswers_ShouldFailAsNetworkAtTheLimitAndFreeTheSession()
	{
		using var harness = new Harness();

		var waiting = harness.Refresher.GetAccessTokenAsync(harness.Refresher.SessionVersion, CancellationToken.None);
		await harness.WaitUntilExchangedAsync();
		harness.Clock.Advance(AccessTokenRefresher.RefreshLimit);
		var result = await waiting.WaitAsync(Patience);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(AccountErrors.NetworkCode);
		harness.Store.Current.Should().Be(Expired);
		await harness.Refresher.ForgetSessionAsync(CancellationToken.None).WaitAsync(Patience);
		harness.Store.Current.Should().BeNull();
	}
	#endregion

	#region Session Change Tests
	/// <summary>
	/// Verifies that a sign-out waits for the refresh of a cancelled request, whose save would otherwise bring the session back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ForgetSessionAsync_WhileTheRefreshOfACancelledRequestRuns_ShouldLeaveNoSession()
	{
		using var harness = new Harness();
		await CancelARequestDuringTheRefreshAsync(harness);

		var signingOut = harness.Refresher.ForgetSessionAsync(CancellationToken.None);
		signingOut.IsCompleted.Should().BeFalse("the refresh still runs and would save its tokens after the sign-out");
		harness.LetTheApiAnswer();
		await signingOut.WaitAsync(Patience);

		harness.Store.Current.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a sign-in to another account waits for the refresh of a cancelled request and then replaces its tokens.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartSessionAsync_WhileTheRefreshOfACancelledRequestRuns_ShouldKeepTheNewSession()
	{
		using var harness = new Harness();
		var other = new SessionTokens("other-access", Start.AddMinutes(10), "other-refresh");
		await CancelARequestDuringTheRefreshAsync(harness);

		var signingIn = harness.Refresher.StartSessionAsync(other, CancellationToken.None);
		signingIn.IsCompleted.Should().BeFalse("the refresh still runs and would save its tokens over the new session");
		harness.LetTheApiAnswer();
		await signingIn.WaitAsync(Patience);

		harness.Store.Current.Should().Be(other);
	}
	#endregion
}
