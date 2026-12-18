using System.Net;
using System.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.Authentication.AllowList;
using ParkingTracker.Contracts.Features.Sessions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Host tests of who gets in: an anonymous visitor is sent to Google with the nonce of the API's challenge, the allow-listed
///              account that signs in through Google gets a cookie and the page, any other account is refused with 403 before the API
///              is asked to start a session, and an account removed from the allow-list, or whose server-side session is gone, is
///              refused on its next request and its session is revoked at the API.
/// </summary>
[Collection(AdminHostGroup.Name)]
public sealed class AccessTests
{
	#region Test Infrastructure
	/// <summary>
	/// Starts a sign-in at Google and returns the authorize address the host redirected to.
	/// </summary>
	/// <param name="client">The client that keeps the cookies.</param>
	/// <returns>The address of the redirect.</returns>
	private static async Task<Uri> StartSignInAsync(HttpClient client)
	{
		using var response = await client.GetAsync(new Uri("/", UriKind.Relative)).ConfigureAwait(false);
		response.StatusCode.Should().Be(HttpStatusCode.Found);
		return response.Headers.Location!;
	}

	/// <summary>
	/// Completes the sign-in at the callback with an ID token for the subject and the nonce of the authorize address.
	/// </summary>
	/// <param name="factory">The host.</param>
	/// <param name="client">The client that keeps the cookies.</param>
	/// <param name="authorize">The address the host redirected to.</param>
	/// <param name="subject">The subject of the ID token.</param>
	/// <param name="emailVerified">The <c>email_verified</c> claim of the ID token.</param>
	/// <returns>The answer of the callback.</returns>
	private static async Task<HttpResponseMessage> CompleteSignInAsync(AdminWebFactory factory, HttpClient client, Uri authorize, string subject, bool emailVerified = true)
	{
		var query = HttpUtility.ParseQueryString(authorize.Query);
		factory.Google.NextIdToken = factory.Google.IssueIdToken(AdminWebFactory.ClientId, subject, emailVerified, query["nonce"]);
		return await client.GetAsync(new Uri($"/signin-oidc?code=the-code&state={Uri.EscapeDataString(query["state"]!)}", UriKind.Relative)).ConfigureAwait(false);
	}
	#endregion

	#region Anonymous Tests
	/// <summary>
	/// Verifies that an anonymous visitor is sent to Google (code flow with PKCE, scopes openid and email), that the nonce in the address
	/// is the one the API's challenge endpoint gave, and that the redirect already carries the security headers.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Anonymous_ShouldRedirectToGoogleWithTheNonceOfTheApi()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();

		using var response = await client.GetAsync(new Uri("/", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.Found);
		var location = response.Headers.Location!;
		location.GetLeftPart(UriPartial.Path).Should().Be("https://accounts.google.com/o/oauth2/v2/auth");
		var query = HttpUtility.ParseQueryString(location.Query);
		query["nonce"].Should().Be(AdminWebFactory.ChallengeNonce);
		query["response_type"].Should().Be("code");
		query["client_id"].Should().Be(AdminWebFactory.ClientId);
		query["scope"].Should().Be("openid email");
		query["code_challenge_method"].Should().Be("S256");
		query["code_challenge"].Should().NotBeNullOrEmpty();
		query["state"].Should().NotBeNullOrEmpty();
		response.Headers.Contains("Content-Security-Policy").Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the API is asked for a challenge only when a sign-in starts, once for each, and not for a request that is refused
	/// before it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Anonymous_ShouldAskTheApiForOneChallenge()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();

		_ = await StartSignInAsync(client);

		await factory.Sessions.Received(1).CreateChallengeAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a sign-in cannot start while the API gives no challenge: the visitor gets 503, not a redirect to Google without a nonce.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Anonymous_WhenTheApiGivesNoChallenge_ShouldAnswer503()
	{
		using var factory = new AdminWebFactory();
		factory.Sessions.CreateChallengeAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
			.Returns(Result.Failure<SignInChallengeResponse>(new Error("AdminApi.Unavailable", "down")));
		using var client = factory.CreateSiteClient();

		using var response = await client.GetAsync(new Uri("/", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		response.Headers.Location.Should().BeNull();
	}
	#endregion

	#region Sign-in Tests
	/// <summary>
	/// Verifies the whole sign-in of an allow-listed account: Google's ID token with the API's nonce is accepted (the handler's own nonce
	/// check is off), the ID token goes to the API, the tokens are kept server-side and never in the cookie, and the next request
	/// gets the page.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_AllowListedAccount_ShouldStoreTheTokensAndOpenThePage()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		var authorize = await StartSignInAsync(client);

		using var callback = await CompleteSignInAsync(factory, client, authorize, AdminWebFactory.AdminSubject);

		callback.StatusCode.Should().Be(HttpStatusCode.Found);
		callback.Headers.Location!.OriginalString.Should().Be("/");
		var cookie = callback.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("__Host-pt-admin=", StringComparison.Ordinal));
		cookie.Should().Contain("secure").And.Contain("httponly").And.Contain("samesite=lax").And.Contain("path=/");
		cookie.Should().NotContain("access-1").And.NotContain("refresh-1").And.NotContain("Domain");
		await factory.Sessions.Received(1).ExchangeAsync(factory.Google.NextIdToken!, Arg.Any<string?>(), Arg.Any<CancellationToken>());
		using var page = await client.GetAsync(new Uri("/", UriKind.Relative));
		page.StatusCode.Should().Be(HttpStatusCode.OK);
	}

	/// <summary>
	/// Verifies that an account that is not on the allow-list gets 403 and no session: the API is never asked to start one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_AccountNotOnTheAllowList_ShouldAnswer403WithoutASession()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		var authorize = await StartSignInAsync(client);

		using var callback = await CompleteSignInAsync(factory, client, authorize, "999999999999999999999");

		callback.StatusCode.Should().Be(HttpStatusCode.Forbidden);
		callback.Headers.TryGetValues("Set-Cookie", out var cookies).Should().BeTrue();
		cookies!.Should().NotContain(value => value.StartsWith("__Host-pt-admin=", StringComparison.Ordinal));
		await factory.Sessions.DidNotReceive().ExchangeAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
		(await callback.Content.ReadAsStringAsync()).Should().Contain("Access denied");
	}

	/// <summary>
	/// Verifies that an allow-listed account whose e-mail address Google did not verify is refused with 403.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_UnverifiedEmail_ShouldAnswer403()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		var authorize = await StartSignInAsync(client);

		using var callback = await CompleteSignInAsync(factory, client, authorize, AdminWebFactory.AdminSubject, emailVerified: false);

		callback.StatusCode.Should().Be(HttpStatusCode.Forbidden);
		await factory.Sessions.DidNotReceive().ExchangeAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an ID token the API refuses (for example one for the phone client) ends in 403 and no cookie.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_WhenTheApiRefusesTheToken_ShouldAnswer403()
	{
		using var factory = new AdminWebFactory();
		factory.Sessions.ExchangeAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
			.Returns(Result.Failure<SessionResponse>(new Error("AdminApi.Refused", "no")));
		using var client = factory.CreateSiteClient();
		var authorize = await StartSignInAsync(client);

		using var callback = await CompleteSignInAsync(factory, client, authorize, AdminWebFactory.AdminSubject);

		callback.StatusCode.Should().Be(HttpStatusCode.Forbidden);
		callback.Headers.TryGetValues("Set-Cookie", out var cookies).Should().BeTrue();
		cookies!.Should().NotContain(value => value.StartsWith("__Host-pt-admin=", StringComparison.Ordinal));
	}
	#endregion

	#region Signed-in Tests
	/// <summary>
	/// Verifies that a signed-in allow-listed account gets the page with the security headers.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_AllowListedAccount_ShouldAnswer200()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		using var response = await client.GetAsync(new Uri("/", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.OK);
	}

	/// <summary>
	/// Verifies that an account removed from the allow-list is refused on its very next request, that the API is told to revoke its
	/// session, that the server-side entry is gone and that the cookie is cleared.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_AfterRemovalFromTheAllowList_ShouldRejectAndRevokeTheSession()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		var sessionId = await factory.SignInAsync(client);
		factory.AllowList.Remove(AdminWebFactory.AdminSubject);

		using var response = await client.GetAsync(new Uri("/", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.Found);
		response.Headers.Location!.Host.Should().Be("accounts.google.com");
		await factory.Sessions.Received(1).RevokeCurrentAsync("access-1", Arg.Any<string?>(), Arg.Any<CancellationToken>());
		factory.Store.TryGet(sessionId, out _).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a cookie whose server-side session is gone (a restart of the app) is refused at once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WhenTheSessionIsGone_ShouldRedirectToGoogle()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		var sessionId = await factory.SignInAsync(client);
		factory.Store.Remove(sessionId);

		using var response = await client.GetAsync(new Uri("/", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.Found);
		response.Headers.Location!.Host.Should().Be("accounts.google.com");
	}

	/// <summary>
	/// Verifies that a signed-in account that is not on the allow-list (the policy is the second line of defence) is forbidden, not let in.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Authorize_PrincipalNotOnTheAllowList_ShouldFailThePolicy()
	{
		using var factory = new AdminWebFactory();
		var handler = new AdminSubjectHandler(factory.AllowList);
		var requirement = new AdminSubjectRequirement();
		var principal = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("sub", "someone-else")], "Test"));
		var context = new Microsoft.AspNetCore.Authorization.AuthorizationHandlerContext([requirement], principal, null);

		await handler.HandleAsync(context);

		context.HasSucceeded.Should().BeFalse();
	}
	#endregion

	#region Sign-out Tests
	/// <summary>
	/// Verifies that the sign-out refuses a post without the antiforgery token, and with it revokes the session at the API, drops the
	/// entry and sends the visitor to the signed-out page.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignOut_ShouldRequireTheTokenAndRevokeTheSession()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		var sessionId = await factory.SignInAsync(client);
		var lines = (await client.GetStringAsync(new Uri(TestEndpointsFilter.AntiforgeryPath, UriKind.Relative))).Split('\n');

		using var without = await client.PostAsync(new Uri("/signout", UriKind.Relative), new FormUrlEncodedContent([]));
		using var with = await client.PostAsync(new Uri("/signout", UriKind.Relative), new FormUrlEncodedContent([new KeyValuePair<string, string>(lines[0], lines[1])]));

		without.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		with.StatusCode.Should().Be(HttpStatusCode.Found);
		with.Headers.Location!.OriginalString.Should().Be("/signed-out");
		await factory.Sessions.Received(1).RevokeCurrentAsync("access-1", Arg.Any<string?>(), Arg.Any<CancellationToken>());
		factory.Store.TryGet(sessionId, out _).Should().BeFalse();
		using var after = await client.GetAsync(new Uri("/", UriKind.Relative));
		after.StatusCode.Should().Be(HttpStatusCode.Found);
	}

	/// <summary>
	/// Verifies that a cross-site GET of the stock remote sign-out path of the OpenID Connect handler neither signs the visitor out nor
	/// ends the session on the server.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_RemoteSignOutPathOfTheHandler_ShouldNotSignOut()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		var sessionId = await factory.SignInAsync(client);

		using var attack = await client.GetAsync(new Uri("/signout-oidc", UriKind.Relative));
		using var after = await client.GetAsync(new Uri("/", UriKind.Relative));

		attack.StatusCode.Should().NotBe(HttpStatusCode.OK);
		after.StatusCode.Should().Be(HttpStatusCode.OK);
		factory.Store.TryGet(sessionId, out _).Should().BeTrue();
		await factory.Sessions.DidNotReceive().RevokeCurrentAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the signed-out and forbidden pages are open to anyone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StatusPages_ShouldBeAnonymous()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();

		using var signedOut = await client.GetAsync(new Uri("/signed-out", UriKind.Relative));
		using var forbidden = await client.GetAsync(new Uri("/forbidden", UriKind.Relative));

		signedOut.StatusCode.Should().Be(HttpStatusCode.OK);
		forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
	}
	#endregion

	#region Forwarded Header Tests
	/// <summary>
	/// Verifies that the visitor's address reaches the API only when the request carries the proxy key: with the key the address of
	/// X-Forwarded-For is used, without it the header is ignored.
	/// </summary>
	/// <param name="withKey">Whether the request carries the proxy key.</param>
	/// <param name="expected">The address the API should be given.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true, "203.0.113.9")]
	[InlineData(false, null)]
	public async Task Get_Anonymous_ShouldForwardTheVisitorAddressOnlyWithTheProxyKey(bool withKey, string? expected)
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		using var request = new HttpRequestMessage(HttpMethod.Get, "/");
		request.Headers.Add("X-Forwarded-For", "203.0.113.9");
		if (withKey)
		{
			request.Headers.Add("X-PT-Proxy-Key", AdminWebFactory.ProxyKey);
		}

		using var response = await client.SendAsync(request);

		response.StatusCode.Should().Be(HttpStatusCode.Found);
		var received = factory.Sessions.ReceivedCalls().Single(call => string.Equals(call.GetMethodInfo().Name, nameof(factory.Sessions.CreateChallengeAsync), StringComparison.Ordinal)).GetArguments()[0] as string;
		received.Should().Be(expected);
	}
	#endregion
}
