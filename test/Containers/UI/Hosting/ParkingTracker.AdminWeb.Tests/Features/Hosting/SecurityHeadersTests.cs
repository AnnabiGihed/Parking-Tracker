using System.Net;
using ParkingTracker.AdminWeb.Features.Hosting;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Host tests of the security headers (architecture 6.x): HSTS, the content security policy with its directives,
///              nosniff, no referrer and the permissions policy are on every answer, redirects, refusals and the health endpoints
///              included, and the policy of the app itself allows no inline script.
/// </summary>
[Collection(AdminHostGroup.Name)]
public sealed class SecurityHeadersTests
{
	#region Test Infrastructure
	/// <summary>
	/// Asserts that an answer carries the five headers with the expected values.
	/// </summary>
	/// <param name="response">The answer.</param>
	private static void ShouldCarryTheHeaders(HttpResponseMessage response)
	{
		response.Headers.GetValues("Strict-Transport-Security").Should().ContainSingle().Which.Should().Contain("max-age=31536000").And.Contain("includeSubDomains");
		var policy = response.Headers.GetValues("Content-Security-Policy").Should().ContainSingle().Subject;
		policy.Should().Contain("default-src 'self'").And.Contain("frame-ancestors 'none'").And.Contain("base-uri 'self'")
			.And.Contain("connect-src 'self';").And.NotContain("wss:").And.Contain("img-src 'self' data:").And.Contain("form-action 'self' https://accounts.google.com");
		response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle().Which.Should().Be("nosniff");
		response.Headers.GetValues("Referrer-Policy").Should().ContainSingle().Which.Should().Be("no-referrer");
		response.Headers.GetValues("Permissions-Policy").Should().ContainSingle().Which.Should().Contain("camera=()").And.Contain("geolocation=()");
	}
	#endregion

	#region Header Tests
	/// <summary>
	/// Verifies the headers on a redirect, a page, the two pages outside the shell and the health endpoints, and that the policy of the
	/// app allows scripts from the app only.
	/// </summary>
	/// <param name="signedIn">Whether the visitor is signed in.</param>
	/// <param name="path">The path to request.</param>
	/// <param name="status">The status the path answers.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false, "/", HttpStatusCode.Found)]
	[InlineData(true, "/", HttpStatusCode.OK)]
	[InlineData(false, "/signed-out", HttpStatusCode.OK)]
	[InlineData(false, "/forbidden", HttpStatusCode.Forbidden)]
	[InlineData(false, "/health/live", HttpStatusCode.OK)]
	[InlineData(false, "/does-not-exist", HttpStatusCode.Found)]
	public async Task Get_ShouldCarryTheSecurityHeaders(bool signedIn, string path, HttpStatusCode status)
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		if (signedIn)
		{
			_ = await factory.SignInAsync(client);
		}

		using var response = await client.GetAsync(new Uri(path, UriKind.Relative));

		response.StatusCode.Should().Be(status);
		ShouldCarryTheHeaders(response);
		response.Headers.GetValues("Content-Security-Policy").Single().Should().Contain("script-src 'self';").And.NotContain("script-src 'self' 'unsafe-inline'");
	}

	/// <summary>
	/// Verifies that the headers are also on a refusal by the rate limiter.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WhenRateLimited_ShouldCarryTheSecurityHeaders()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		HttpResponseMessage? refused = null;
		for (var attempt = 0; attempt <= AdminRateLimiting.AnonymousPerMinute; attempt++)
		{
			refused?.Dispose();
			refused = await client.GetAsync(new Uri("/", UriKind.Relative));
		}

		using (refused)
		{
			refused!.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
			ShouldCarryTheHeaders(refused);
		}
	}

	/// <summary>
	/// Verifies that the server does not name itself.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_ShouldNotSendAServerHeader()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();

		using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

		response.Headers.Contains("Server").Should().BeFalse();
	}
	#endregion
}
