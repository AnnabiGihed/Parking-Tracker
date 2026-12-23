using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Authentication;
using ParkingTracker.AdminWeb.Features.Jobs;
using ParkingTracker.AdminWeb.Features.Localization;
using ParkingTracker.AdminWeb.Features.Shell;
using ParkingTracker.ServiceDefaults.Features.Hosting;
using ParkingTracker.ServiceDefaults.Features.ReverseProxy;
using Pivot.Framework.Containers.API.Middleware;
using Pivot.Framework.Containers.AspNetCore.ReverseProxy;
using Radzen;

namespace ParkingTracker.AdminWeb.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The composition of the admin web app (architecture 3.10, ADR-0017). The registrations: the secrets as files, the service
///              defaults, the trust in the proxy, the sign-in with Google and the policy <c>AdminOnly</c> as the fallback policy, the
///              typed clients of the API, the languages of the app (English, French and Dutch, chosen from the language stored
///              with the account, then the browser's <c>Accept-Language</c> header, English by default; ADR-0044), the read-only
///              Hangfire dashboard, antiforgery, the rate limits, the Data Protection keys (kept on a volume when
///              <c>DataProtection:KeysPath</c> is set, so the sign-in cookie survives a restart of the container), Blazor Server
///              with Radzen. The pipeline: the security headers first, so every answer carries them; the request language; the
///              proxy key and the forwarded headers; the sign-in callback limit; routing, authentication, the rate limiter,
///              authorization, antiforgery;
///              then the endpoints, all behind the fallback policy except the two health endpoints, the static assets and the
///              signed-out and forbidden pages.
/// </summary>
public static class AdminWebHostExtensions
{
	#region Constants
	/// <summary>
	/// The folder where the server mounts its secrets as one file per key, named like the configuration key with "__" for ":".
	/// </summary>
	public const string SecretsDirectory = "/run/secrets";

	/// <summary>
	/// The configuration key of the folder that keeps the Data Protection keys.
	/// </summary>
	public const string KeysPathKey = "DataProtection:KeysPath";
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers everything the admin app needs.
	/// </summary>
	/// <param name="builder">The web application builder.</param>
	/// <returns>The same builder.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	public static WebApplicationBuilder AddParkingAdminWeb(this WebApplicationBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		_ = builder.Configuration.AddKeyPerFile(SecretsDirectory, optional: true);
		_ = builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
		_ = builder.AddServiceDefaults();
		_ = builder.Services.AddParkingProxyTrust(builder.Configuration);
		_ = builder.Services.AddAdminAuthentication(builder.Configuration);
		_ = builder.Services.AddAdminApi(builder.Configuration);
		AddLanguages(builder);
		_ = builder.Services.AddJobsDashboard(builder.Configuration);
		_ = builder.Services.AddAdminRateLimiting();
		_ = builder.Services.AddAntiforgery(options =>
		{
			options.Cookie.Name = "__Host-pt-antiforgery";
			options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
			options.Cookie.SameSite = SameSiteMode.Strict;
		});
		AddDataProtection(builder);
		_ = builder.Services.AddRazorComponents().AddInteractiveServerComponents();
		_ = builder.Services.AddRadzenComponents();
		return builder;
	}

	/// <summary>
	/// Builds the request pipeline.
	/// </summary>
	/// <param name="app">The web application.</param>
	/// <returns>The same web application.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	public static WebApplication UseParkingAdminWeb(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);
		_ = app.UseMiddleware<SecurityHeadersMiddleware>();
		_ = app.UsePivotBrowserSecurityHeaders(SecurityHeadersMiddleware.PermissionsPolicy);
		if (!app.Environment.IsDevelopment())
		{
			_ = app.UseExceptionHandler(errors => errors.Run(context =>
			{
				context.Response.StatusCode = StatusCodes.Status500InternalServerError;
				return Task.CompletedTask;
			}));
		}

		_ = app.UseRequestLocalization();
		_ = app.UsePivotReverseProxyTrust();
		_ = app.UseMiddleware<SignInRateLimitMiddleware>();
		_ = app.UseRouting();
		_ = app.UseAuthentication();
		_ = app.UseRateLimiter();
		_ = app.UseAuthorization();
		_ = app.UseAntiforgery();
		_ = app.MapStaticAssets().AllowAnonymous();
		_ = app.MapGroup(string.Empty).AllowAnonymous().MapDefaultEndpoints();
		_ = app.MapSignOut();
		_ = app.MapLanguage();
		_ = app.MapJobsDashboard();
		_ = app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
		return app;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Registers the localizers and the languages of a request: the language stored with the account (a claim of the cookie), then the
	/// browser's <c>Accept-Language</c> header, then English.
	/// </summary>
	/// <param name="builder">The web application builder.</param>
	private static void AddLanguages(WebApplicationBuilder builder)
	{
		_ = builder.Services.AddLocalization();
		_ = builder.Services.Configure<RequestLocalizationOptions>(options =>
		{
			var cultures = AdminLanguages.All.Select(language => new CultureInfo(language)).ToList();
			options.DefaultRequestCulture = new RequestCulture(AdminLanguages.Default);
			options.SupportedCultures = cultures;
			options.SupportedUICultures = cultures;
			options.RequestCultureProviders.Clear();
			options.RequestCultureProviders.Add(new AccountLanguageCultureProvider());
			options.RequestCultureProviders.Add(new AcceptLanguageHeaderRequestCultureProvider());
		});
	}

	/// <summary>
	/// Keeps the Data Protection keys in a folder when one is configured; the keys protect the sign-in cookie and the antiforgery tokens.
	/// </summary>
	/// <param name="builder">The web application builder.</param>
	private static void AddDataProtection(WebApplicationBuilder builder)
	{
		var protection = builder.Services.AddDataProtection().SetApplicationName("parking-admin");
		var keysPath = builder.Configuration[KeysPathKey];
		if (!string.IsNullOrWhiteSpace(keysPath))
		{
			_ = protection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
		}
	}
	#endregion
}
