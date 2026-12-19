using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.Domain.Features.Availability.Services;

namespace ParkingTracker.ApiService.Features.RateLimiting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Registers the rate limits of the API: a global concurrency limit, the per-address policy of the health endpoints, the per-address
///              sliding windows of the session endpoints and of the refresh endpoint, the per-account token bucket of the authenticated endpoints, the smaller per-account token bucket of the profile endpoints, the per-account token bucket of the data endpoints (the numbers of the account policy, a bucket of its own) and the per-account sliding window of the spot availability events (20 per hour) and the per-account token bucket of the admin endpoints (60 per minute, a burst of 20).
///              A refusal answers 429 with a Retry-After header in seconds and a problem document.
/// </summary>
public static class RateLimitingExtensions
{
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
		return services.AddRateLimiter(options =>
		{
			options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
			options.OnRejected = WriteRejectionAsync;
			options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(_ => RateLimitPartition.GetConcurrencyLimiter(
				"global",
				_ => new ConcurrencyLimiterOptions { PermitLimit = RateLimitSettings.GlobalConcurrencyLimit, QueueLimit = 0 }));
			_ = options.AddPolicy(RateLimitSettings.HealthPolicyName, context => RateLimitPartition.GetFixedWindowLimiter(
				ClientAddressKey.From(context.Connection.RemoteIpAddress),
				_ => new FixedWindowRateLimiterOptions
				{
					PermitLimit = RateLimitSettings.HealthPermitsPerWindow,
					Window = RateLimitSettings.HealthWindow,
					QueueLimit = 0,
				}));
			_ = options.AddPolicy(RateLimitSettings.SessionPolicyName, context => RateLimitPartition.GetSlidingWindowLimiter(
				ClientAddressKey.From(context.Connection.RemoteIpAddress),
				_ => new SlidingWindowRateLimiterOptions
				{
					PermitLimit = RateLimitSettings.SessionPermitsPerWindow,
					Window = RateLimitSettings.SessionWindow,
					SegmentsPerWindow = RateLimitSettings.SessionSegmentsPerWindow,
					QueueLimit = 0,
				}));
			_ = options.AddPolicy(RateLimitSettings.RefreshPolicyName, context => RateLimitPartition.GetSlidingWindowLimiter(
				ClientAddressKey.From(context.Connection.RemoteIpAddress),
				_ => new SlidingWindowRateLimiterOptions
				{
					PermitLimit = RateLimitSettings.RefreshPermitsPerWindow,
					Window = RateLimitSettings.RefreshWindow,
					SegmentsPerWindow = RateLimitSettings.RefreshSegmentsPerWindow,
					QueueLimit = 0,
				}));
			AddAccountBucket(options, RateLimitSettings.AccountPolicyName, RateLimitSettings.AccountBurst, RateLimitSettings.AccountTokensPerPeriod, RateLimitSettings.AccountReplenishmentPeriod);
			AddAccountBucket(options, RateLimitSettings.DataPolicyName, RateLimitSettings.AccountBurst, RateLimitSettings.AccountTokensPerPeriod, RateLimitSettings.AccountReplenishmentPeriod);
			AddAccountBucket(options, RateLimitSettings.ProfilePolicyName, RateLimitSettings.ProfileBurst, RateLimitSettings.ProfileTokensPerPeriod, RateLimitSettings.ProfileReplenishmentPeriod);
			_ = options.AddPolicy(RateLimitSettings.AvailabilityPolicyName, context => RateLimitPartition.GetSlidingWindowLimiter(
				AccountKey(context),
				_ => new SlidingWindowRateLimiterOptions
				{
					PermitLimit = AvailabilityThresholds.EventsPerAccountPerHour,
					Window = RateLimitSettings.AvailabilityWindow,
					SegmentsPerWindow = RateLimitSettings.AvailabilitySegmentsPerWindow,
					QueueLimit = 0,
				}));
			AddAccountBucket(options, RateLimitSettings.AdminPolicyName, RateLimitSettings.AdminBurst, RateLimitSettings.AdminTokensPerPeriod, RateLimitSettings.AccountReplenishmentPeriod);
		});
	}
	#endregion

	#region Private Helpers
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
		_ = options.AddPolicy(name, context => RateLimitPartition.GetTokenBucketLimiter(
			AccountKey(context),
			_ => new TokenBucketRateLimiterOptions
			{
				TokenLimit = burst,
				TokensPerPeriod = tokensPerPeriod,
				ReplenishmentPeriod = period,
				AutoReplenishment = true,
				QueueLimit = 0,
			}));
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
			? $"address:{ClientAddressKey.From(context.Connection.RemoteIpAddress)}"
			: $"account:{subject}";
	}

	/// <summary>
	/// Answers a refused request with 429, the Retry-After header and a problem document.
	/// </summary>
	/// <param name="context">The rejection context.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that completes when the answer is written.</returns>
	private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
	{
		var retryAfterSeconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
			? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
			: RateLimitSettings.DefaultRetryAfterSeconds;
		var response = context.HttpContext.Response;
		response.StatusCode = StatusCodes.Status429TooManyRequests;
		response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
		var problem = new ProblemDetails { Status = StatusCodes.Status429TooManyRequests, Title = "Too many requests" }; // not-user-text: written outside MVC; the client shows its own text (ADR-0044, section 5)
		await response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
