using System.Globalization;
using System.Threading.RateLimiting;

namespace ParkingTracker.AdminWeb.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rate limits of the admin app, per client address (the /64 for IPv6): 20 requests a minute for an anonymous visitor
///              and for the sign-in callback, 300 a minute for a signed-in one, and a separate allowance for the health endpoints so a
///              probe never takes a visitor's share. The callback <c>/signin-oidc</c> is answered by the authentication middleware
///              before the rate limiter, so <see cref="SignInRateLimitMiddleware"/> applies <see cref="AnonymousPerMinute"/> to it
///              earlier. A refusal answers 429 with <c>Retry-After</c>.
/// </summary>
public static class AdminRateLimiting
{
	#region Constants
	/// <summary>
	/// The requests a minute of an anonymous visitor and of the sign-in callback.
	/// </summary>
	public const int AnonymousPerMinute = 20;

	/// <summary>
	/// The requests a minute of a signed-in visitor.
	/// </summary>
	public const int SignedInPerMinute = 300;

	/// <summary>
	/// The requests a minute to the health endpoints, per address.
	/// </summary>
	public const int HealthPerMinute = 120;
	#endregion

	#region Static Instances
	/// <summary>
	/// The length of every window.
	/// </summary>
	private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the rate limiter with the global limit of the app.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddAdminRateLimiting(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		return services.AddRateLimiter(options =>
		{
			options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
			options.OnRejected = WriteRejectionAsync;
			options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(Partition);
		});
	}

	/// <summary>
	/// Builds the fixed window of an address for the sign-in callback.
	/// </summary>
	/// <param name="context">The HTTP context.</param>
	/// <returns>The partition of the address.</returns>
	public static RateLimitPartition<string> SignInPartition(HttpContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		return Fixed($"signin:{ClientAddressKey.From(context.Connection.RemoteIpAddress)}", AnonymousPerMinute);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Chooses the window of a request: health, signed in or anonymous.
	/// </summary>
	/// <param name="context">The HTTP context.</param>
	/// <returns>The partition of the request.</returns>
	private static RateLimitPartition<string> Partition(HttpContext context)
	{
		var address = ClientAddressKey.From(context.Connection.RemoteIpAddress);
		if (context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
		{
			return Fixed($"health:{address}", HealthPerMinute);
		}

		return context.User.Identity?.IsAuthenticated == true
			? Fixed($"user:{address}", SignedInPerMinute)
			: Fixed($"anonymous:{address}", AnonymousPerMinute);
	}

	/// <summary>
	/// Builds a fixed window partition.
	/// </summary>
	/// <param name="key">The key of the partition.</param>
	/// <param name="permits">The requests a window allows.</param>
	/// <returns>The partition.</returns>
	private static RateLimitPartition<string> Fixed(string key, int permits)
	{
		return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = Window, QueueLimit = 0 });
	}

	/// <summary>
	/// Answers a refused request with 429 and the time to wait.
	/// </summary>
	/// <param name="context">The rejection context.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that completes when the answer is written.</returns>
	private static ValueTask WriteRejectionAsync(Microsoft.AspNetCore.RateLimiting.OnRejectedContext context, CancellationToken cancellationToken)
	{
		var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)) : (int)Window.TotalSeconds;
		context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
		context.HttpContext.Response.Headers.RetryAfter = retryAfter.ToString(CultureInfo.InvariantCulture);
		return ValueTask.CompletedTask;
	}
	#endregion
}
