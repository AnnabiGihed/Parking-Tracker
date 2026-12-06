namespace ParkingTracker.AdminWeb.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Adds the security headers of architecture 6.x to every response, redirects, refusals and rate-limit answers included:
///              HSTS, the content security policy, <c>X-Content-Type-Options: nosniff</c>, <c>Referrer-Policy: no-referrer</c> and a
///              <c>Permissions-Policy</c> that turns the browser features off. It is the first middleware, and it sets the headers when
///              the response starts, so a later step that answers early cannot leave them out.
///              The policy allows scripts only from the app itself. Styles may also be inline (<c>style-src 'unsafe-inline'</c>)
///              because Radzen components set <c>style</c> attributes (column widths, gaps, the dialog layer); no script may be
///              inline. The read-only dashboard at /jobs gets the same policy plus inline scripts, because the dashboard writes its
///              own configuration into the page (see <see cref="JobsDashboardPolicy"/>).
/// </summary>
public sealed class SecurityHeadersMiddleware
{
	#region Constants
	/// <summary>
	/// The content security policy of the app.
	/// </summary>
	public const string ContentSecurityPolicy =
		"default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self'; img-src 'self' data:; " +
		"object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self' https://accounts.google.com";

	/// <summary>
	/// The content security policy of the read-only job dashboard: the policy of the app with inline scripts allowed.
	/// </summary>
	public const string JobsDashboardPolicy =
		"default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; connect-src 'self'; img-src 'self' data:; " +
		"object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";

	/// <summary>
	/// The path of the dashboard.
	/// </summary>
	public const string JobsPath = "/jobs";

	/// <summary>
	/// The value of <c>Strict-Transport-Security</c>: one year, subdomains included.
	/// </summary>
	private const string StrictTransportSecurity = "max-age=31536000; includeSubDomains";

	/// <summary>
	/// The value of <c>Permissions-Policy</c>: no feature the admin app does not use.
	/// </summary>
	private const string PermissionsPolicy = "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()";
	#endregion

	#region Fields
	/// <summary>
	/// The next step of the pipeline.
	/// </summary>
	private readonly RequestDelegate next;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SecurityHeadersMiddleware"/> class.
	/// </summary>
	/// <param name="next">The next step of the pipeline.</param>
	public SecurityHeadersMiddleware(RequestDelegate next)
	{
		this.next = next;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the headers for the response of one request, then continues the pipeline.
	/// </summary>
	/// <param name="context">The HTTP context.</param>
	/// <returns>A task that completes when the rest of the pipeline has run.</returns>
	public Task InvokeAsync(HttpContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		// Decided here: the dashboard runs in a branch that moves the path to the path base before the response starts.
		var policy = context.Request.Path.StartsWithSegments(JobsPath, StringComparison.OrdinalIgnoreCase) ? JobsDashboardPolicy : ContentSecurityPolicy;
		context.Response.OnStarting(static state => SetHeaders(((HttpContext Context, string Policy))state), (context, policy));
		return next(context);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sets the headers when the response starts.
	/// </summary>
	/// <param name="state">The HTTP context and the content security policy chosen for the request.</param>
	/// <returns>A completed task.</returns>
	private static Task SetHeaders((HttpContext Context, string Policy) state)
	{
		var headers = state.Context.Response.Headers;
		headers.StrictTransportSecurity = StrictTransportSecurity;
		headers.ContentSecurityPolicy = state.Policy;
		headers.XContentTypeOptions = "nosniff";
		headers["Referrer-Policy"] = "no-referrer";
		headers["Permissions-Policy"] = PermissionsPolicy;
		return Task.CompletedTask;
	}
	#endregion
}
