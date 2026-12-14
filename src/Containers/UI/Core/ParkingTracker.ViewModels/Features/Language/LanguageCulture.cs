using System.Globalization;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.ViewModels.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Puts a language of the app on the cultures of the process (ADR-0044, section 3). The UI culture is the language itself
///              (<c>en</c>, <c>fr</c> or <c>nl</c>), which picks the resource files; the formatting culture is the Belgian one
///              (<c>fr-BE</c>, <c>nl-BE</c>, <c>en-BE</c>) so that dates, times and numbers are written as in Belgium. The Android
///              data of the phone may lack a Belgian culture, in particular <c>en-BE</c>; the culture is then replaced by a nearby one
///              (<c>en-GB</c>, <c>fr-FR</c>, <c>nl-NL</c>) instead of falling back to the invariant formats. Both cultures are set as the
///              default of every thread and never on the calling thread: a culture set on one thread sticks to it (and to what it starts),
///              so the main thread of the app, which draws the screens, would keep the old language after a change.
/// </summary>
public static class LanguageCulture
{
	#region Constants
	/// <summary>
	/// The region of the formatting culture.
	/// </summary>
	private const string BelgianRegion = "BE";
	#endregion

	#region Public Methods
	/// <summary>
	/// Sets the UI culture and the formatting culture that every thread of the process starts from and follows until a thread sets its own.
	/// </summary>
	/// <param name="language">The language to use.</param>
	/// <exception cref="ArgumentNullException"><paramref name="language"/> is <see langword="null"/>.</exception>
	public static void Apply(AppLanguage language)
	{
		ArgumentNullException.ThrowIfNull(language);
		var interfaceCulture = InterfaceCultureOf(language, CultureInfo.GetCultureInfo);
		var formattingCulture = FormattingCultureOf(language, CultureInfo.GetCultureInfo);
		CultureInfo.DefaultThreadCurrentUICulture = interfaceCulture;
		CultureInfo.DefaultThreadCurrentCulture = formattingCulture;
	}
	#endregion

	#region Internal Methods
	/// <summary>
	/// Finds the culture that picks the resources of a language.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <param name="resolve">Gives the culture of a name, or throws <see cref="CultureNotFoundException"/>; the system lookup in production.</param>
	/// <returns>The culture of the language, or the invariant culture (which picks the English resources) when the system does not know it.</returns>
	internal static CultureInfo InterfaceCultureOf(AppLanguage language, Func<string, CultureInfo> resolve)
	{
		try
		{
			return resolve(language.Code);
		}
		catch (CultureNotFoundException)
		{
			return CultureInfo.InvariantCulture;
		}
	}

	/// <summary>
	/// Finds the culture that formats dates and numbers for a language: the Belgian one when the system has it, else a nearby one.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <param name="resolve">Gives the culture of a name, or throws <see cref="CultureNotFoundException"/>; the system lookup in production.</param>
	/// <returns>The culture; the invariant culture only when the system knows neither the Belgian nor the nearby one.</returns>
	internal static CultureInfo FormattingCultureOf(AppLanguage language, Func<string, CultureInfo> resolve)
	{
		return TryFind($"{language.Code}-{BelgianRegion}", resolve)
			?? TryFind(NearbyCultureName(language), resolve)
			?? CultureInfo.InvariantCulture;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Names the culture used when the Belgian one is missing.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <returns>The name of a specific culture of the language.</returns>
	private static string NearbyCultureName(AppLanguage language)
	{
		if (language == AppLanguage.French)
		{
			return "fr-FR";
		}

		return language == AppLanguage.Dutch ? "nl-NL" : "en-GB";
	}

	/// <summary>
	/// Looks a specific culture up. A culture that the system answers with the invariant or a neutral one, which is how ICU data that is
	/// missing shows, counts as not found.
	/// </summary>
	/// <param name="name">The culture name.</param>
	/// <param name="resolve">Gives the culture of a name, or throws.</param>
	/// <returns>The culture, or <see langword="null"/> when the system has no specific culture of that name.</returns>
	private static CultureInfo? TryFind(string name, Func<string, CultureInfo> resolve)
	{
		try
		{
			var culture = resolve(name);
			return culture.IsNeutralCulture || culture.Name.Length == 0 ? null : culture;
		}
		catch (CultureNotFoundException)
		{
			return null;
		}
	}
	#endregion
}
