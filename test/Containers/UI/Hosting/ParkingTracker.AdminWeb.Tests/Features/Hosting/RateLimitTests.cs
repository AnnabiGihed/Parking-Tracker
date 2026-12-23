using System.Net;
using ParkingTracker.AdminWeb.Features.Hosting;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Host tests of the rate limits per address: 20 requests a minute anonymous, 300 for a signed-in visitor, a separate
///              allowance for the health endpoints, and the same 20 for the sign-in callback, which the authentication middleware
///              answers before the rate limiter. A refusal is 429 with <c>Retry-After</c>.
/// </summary>
[Collection(AdminHostGroup.Name)]
public sealed class RateLimitTests
{
	#region Test Infrastructure
	/// <summary>
	/// Sends requests until one is refused or the count is reached.
	/// </summary>
	/// <param name="client">The client.</param>
	/// <param name="path">The path to request.</param>
	/// <param name="count">The most requests to send.</param>
	/// <returns>The statuses of the answers, in order.</returns>
	private static async Task<List<HttpStatusCode>> SendAsync(HttpClient client, string path, int count)
	{
		var statuses = new List<HttpStatusCode>();
		for (var index = 0; index < count; index++)
		{
			using var response = await client.GetAsync(new Uri(path, UriKind.Relative)).ConfigureAwait(false);
			statuses.Add(response.StatusCode);
		}

		return statuses;
	}
	#endregion

	#region Limit Tests
	/// <summary>
	/// Verifies that the 21st anonymous request in a minute is refused with 429, a Retry-After and a problem document that is not cached, and the first 20 are not.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Anonymous_ShouldRefuseTheRequestsAboveTwentyAMinute()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();

		var statuses = await SendAsync(client, "/", AdminRateLimiting.AnonymousPerMinute + 1);
		using var refused = await client.GetAsync(new Uri("/", UriKind.Relative));

		statuses.Take(AdminRateLimiting.AnonymousPerMinute).Should().AllBeEquivalentTo(HttpStatusCode.Found);
		statuses[^1].Should().Be(HttpStatusCode.TooManyRequests);
		refused.Headers.RetryAfter.Should().NotBeNull();
		refused.Headers.CacheControl!.NoStore.Should().BeTrue();
		refused.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
	}

	/// <summary>
	/// Verifies that a signed-in visitor has the larger allowance: more than 20 requests a minute are answered.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_SignedIn_ShouldAllowMoreThanTwentyAMinute()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		var statuses = await SendAsync(client, "/", AdminRateLimiting.AnonymousPerMinute + 10);

		statuses.Should().AllBeEquivalentTo(HttpStatusCode.OK);
	}

	/// <summary>
	/// Verifies that the health endpoints have an allowance of their own: they keep answering after a visitor used up the anonymous one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Health_ShouldHaveItsOwnAllowance()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		_ = await SendAsync(client, "/", AdminRateLimiting.AnonymousPerMinute + 1);

		var statuses = await SendAsync(client, "/health/live", AdminRateLimiting.AnonymousPerMinute + 5);

		statuses.Should().AllBeEquivalentTo(HttpStatusCode.OK);
	}

	/// <summary>
	/// Verifies that the sign-in callback is limited to 20 requests a minute although the authentication middleware answers it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_SignInCallback_ShouldRefuseTheRequestsAboveTwentyAMinute()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();

		var statuses = await SendAsync(client, "/signin-oidc", AdminRateLimiting.AnonymousPerMinute + 1);

		statuses.Take(AdminRateLimiting.AnonymousPerMinute).Should().NotContain(HttpStatusCode.TooManyRequests);
		statuses[^1].Should().Be(HttpStatusCode.TooManyRequests);
	}
	#endregion
}
