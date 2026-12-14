using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.ApiService.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers and uses the language of the API answers (ADR-0044, section 5): the localizers over the resource files, the
///              supported cultures (the languages of <see cref="AppLanguage"/>), the order in which the culture of a request is chosen
///              (the <c>Accept-Language</c> header, then the language stored with the signed-in account, then English), and the
///              filter that writes the texts of the problem answers.
/// </summary>
public static class LocalizationExtensions
{
	#region Public Methods
	/// <summary>
	/// Registers the localizers, the request cultures and the problem texts filter.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingLocalization(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		_ = services.AddLocalization();
		_ = services.Configure<RequestLocalizationOptions>(ConfigureRequestCultures);
		_ = services.Configure<MvcOptions>(options => options.Filters.Add<ProblemTextsFilter>());
		return services;
	}

	/// <summary>
	/// Adds the request localization to the pipeline; it must run after authentication, which gives the user whose stored language
	/// is read.
	/// </summary>
	/// <param name="app">The web application.</param>
	/// <returns>The same web application.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	public static WebApplication UseParkingLocalization(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);
		_ = app.UseRequestLocalization();
		return app;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sets the supported cultures, the default and the providers. The UI culture and the formatting culture are both the language.
	/// </summary>
	/// <param name="options">The options to fill.</param>
	private static void ConfigureRequestCultures(RequestLocalizationOptions options)
	{
		var cultures = AppLanguage.All.Select(language => new CultureInfo(language.Code)).ToList();
		options.DefaultRequestCulture = new RequestCulture(AppLanguage.Default.Code);
		options.SupportedCultures = cultures;
		options.SupportedUICultures = cultures;
		options.RequestCultureProviders.Clear();
		options.RequestCultureProviders.Add(new AcceptLanguageHeaderRequestCultureProvider());
		options.RequestCultureProviders.Add(new AccountLanguageCultureProvider());
	}
	#endregion
}
