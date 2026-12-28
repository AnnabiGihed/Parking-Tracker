using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.Domain.Features.Availability.Services;
using Pivot.Framework.Containers.API.RateLimiting;

namespace ParkingTracker.ApiService.Features.RateLimiting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Registers the rate limits of the API: a global concurrency limit, the per-address policy of the health endpoints, the per-address
///              sliding windows of the session endpoints and of the refresh endpoint, the per-account token bucket of the authenticated endpoints, the smaller per-account token bucket of the profile endpoints, the per-account token bucket of the data endpoints (the numbers of the account policy, a bucket of its own) and the per-account sliding window of the spot availability events (20 per hour) and the per-account token bucket of the admin endpoints (60 per minute, a burst of 20).
///              Pivot writes the refusal: 429 with a Retry-After header in seconds, Cache-Control: no-store and a problem document in English, because it is written outside MVC and the client shows its own text (ADR-0044, section 5).
/// </summary>
public static class RateLimitingExtensions
{
	#region Static Instances
	/// <summary>
	/// Builds the bucket key of a client address: an IPv4 address by itself, an IPv6 address by its /64 network, because one
	/// subscriber holds a whole /64 and could otherwise change address at will.
	/// </summary>
	private static readonly Func<HttpContext, string> AddressKey = ClientIpPartitionKey.Create();
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the rate limiter with the global limit, the named policies and the refusal answer.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingRateLimiting(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		return services.AddPivotRateLimiting(
			AddPolicies,
			RateLimitSettings.DefaultRetryAfterSeconds,
			static () => new ConcurrencyLimiterOptions { PermitLimit = RateLimitSettings.GlobalConcurrencyLimit, QueueLimit = 0 });
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Adds the named policies of the endpoints.
	/// </summary>
	/// <param name="options">The rate limiter options.</param>
	private static void AddPolicies(RateLimiterOptions options)
	{
		_ = options.AddPartitionedFixedWindowLimiter(RateLimitSettings.HealthPolicyName, AddressKey, static () => new FixedWindowRateLimiterOptions
		{
			PermitLimit = RateLimitSettings.HealthPermitsPerWindow,
			Window = RateLimitSettings.HealthWindow,
			QueueLimit = 0,
		});
		_ = options.AddPartitionedSlidingWindowLimiter(RateLimitSettings.SessionPolicyName, AddressKey, static () => new SlidingWindowRateLimiterOptions
		{
			PermitLimit = RateLimitSettings.SessionPermitsPerWindow,
			Window = RateLimitSettings.SessionWindow,
			SegmentsPerWindow = RateLimitSettings.SessionSegmentsPerWindow,
			QueueLimit = 0,
		});
		_ = options.AddPartitionedSlidingWindowLimiter(RateLimitSettings.RefreshPolicyName, AddressKey, static () => new SlidingWindowRateLimiterOptions
		{
			PermitLimit = RateLimitSettings.RefreshPermitsPerWindow,
			Window = RateLimitSettings.RefreshWindow,
			SegmentsPerWindow = RateLimitSettings.RefreshSegmentsPerWindow,
			QueueLimit = 0,
		});
		AddAccountBucket(options, RateLimitSettings.AccountPolicyName, RateLimitSettings.AccountBurst, RateLimitSettings.AccountTokensPerPeriod, RateLimitSettings.AccountReplenishmentPeriod);
		AddAccountBucket(options, RateLimitSettings.DataPolicyName, RateLimitSettings.AccountBurst, RateLimitSettings.AccountTokensPerPeriod, RateLimitSettings.AccountReplenishmentPeriod);
		AddAccountBucket(options, RateLimitSettings.ProfilePolicyName, RateLimitSettings.ProfileBurst, RateLimitSettings.ProfileTokensPerPeriod, RateLimitSettings.ProfileReplenishmentPeriod);
		_ = options.AddPartitionedSlidingWindowLimiter(RateLimitSettings.AvailabilityPolicyName, AccountKey, static () => new SlidingWindowRateLimiterOptions
		{
			PermitLimit = AvailabilityThresholds.EventsPerAccountPerHour,
			Window = RateLimitSettings.AvailabilityWindow,
			SegmentsPerWindow = RateLimitSettings.AvailabilitySegmentsPerWindow,
			QueueLimit = 0,
		});
		_ = options.AddPartitionedSlidingWindowLimiter(RateLimitSettings.CarSharePolicyName, AccountKey, static () => new SlidingWindowRateLimiterOptions
		{
			PermitLimit = RateLimitSettings.CarSharePermitsPerWindow,
			Window = RateLimitSettings.CarShareWindow,
			SegmentsPerWindow = RateLimitSettings.CarShareSegmentsPerWindow,
			QueueLimit = 0,
		});
		AddAccountBucket(options, RateLimitSettings.AdminPolicyName, RateLimitSettings.AdminBurst, RateLimitSettings.AdminTokensPerPeriod, RateLimitSettings.AccountReplenishmentPeriod);
	}

	/// <summary>
	/// Adds a policy that gives each account a token bucket of its own.
	/// </summary>
	/// <param name="options">The rate limiter options.</param>
	/// <param name="name">The name of the policy.</param>
	/// <param name="burst">The capacity of the bucket.</param>
	/// <param name="tokensPerPeriod">The tokens that come back each period.</param>
	/// <param name="period">The replenishment period.</param>
	private static void AddAccountBucket(RateLimiterOptions options, string name, int burst, int tokensPerPeriod, TimeSpan period)
	{
		_ = options.AddPartitionedTokenBucketLimiter(name, AccountKey, () => new TokenBucketRateLimiterOptions
		{
			TokenLimit = burst,
			TokensPerPeriod = tokensPerPeriod,
			ReplenishmentPeriod = period,
			AutoReplenishment = true,
			QueueLimit = 0,
		});
	}

	/// <summary>
	/// Builds the bucket key of a request of the per-account policy: the <c>sub</c> claim of the signed-in user, so one account has
	/// one bucket whatever its address; a request without a user falls back to its client address, so a flood of bad tokens is
	/// limited as well.
	/// </summary>
	/// <param name="context">The request.</param>
	/// <returns>The key, prefixed so that an account and an address never share a bucket.</returns>
	private static string AccountKey(HttpContext context)
	{
		var subject = context.User.Identity?.IsAuthenticated == true ? context.User.FindFirst("sub")?.Value : null;
		return string.IsNullOrEmpty(subject)
			? $"address:{AddressKey(context)}"
			: $"account:{subject}";
	}
	#endregion
}
