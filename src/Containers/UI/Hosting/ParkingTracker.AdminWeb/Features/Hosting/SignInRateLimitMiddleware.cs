using System.Globalization;
using System.Threading.RateLimiting;

namespace ParkingTracker.AdminWeb.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Limits the sign-in callback <c>/signin-oidc</c> to 20 requests a minute per client address. The callback is handled by
///              the authentication middleware, ahead of the rate limiter, and every callback costs the app a token request to Google
///              and a call to the API; this middleware runs before authentication and answers 429 with <c>Retry-After</c> past the limit.
/// </summary>
public sealed class SignInRateLimitMiddleware : IDisposable
{
	#region Constants
	/// <summary>
	/// The path of the sign-in callback.
	/// </summary>
	public const string CallbackPath = "/signin-oidc";
	#endregion

	#region Fields
	/// <summary>
	/// The next step of the pipeline.
	/// </summary>
	private readonly RequestDelegate next;

	/// <summary>
	/// The limiter, one window per address.
	/// </summary>
	private readonly PartitionedRateLimiter<HttpContext> limiter = PartitionedRateLimiter.Create<HttpContext, string>(AdminRateLimiting.SignInPartition);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SignInRateLimitMiddleware"/> class.
	/// </summary>
	/// <param name="next">The next step of the pipeline.</param>
	public SignInRateLimitMiddleware(RequestDelegate next)
	{
		this.next = next;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Counts a request to the callback; continues the pipeline or answers 429.
	/// </summary>
	/// <param name="context">The HTTP context.</param>
	/// <returns>A task that completes when the request is answered.</returns>
	public async Task InvokeAsync(HttpContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		if (context.Request.Path.Equals(CallbackPath, StringComparison.OrdinalIgnoreCase) && !TryAcquire(context))
		{
			context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
			context.Response.Headers.RetryAfter = 60.ToString(CultureInfo.InvariantCulture);
			return;
		}

		await next(context).ConfigureAwait(false);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		limiter.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Takes one permit of the window of the visitor's address.
	/// </summary>
	/// <param name="context">The HTTP context.</param>
	/// <returns><see langword="true"/> when the request is within the limit.</returns>
	private bool TryAcquire(HttpContext context)
	{
		using var lease = limiter.AttemptAcquire(context);
		return lease.IsAcquired;
	}
	#endregion
}
