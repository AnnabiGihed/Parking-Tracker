using Android.OS;
using ParkingTracker.ViewModels.Features.Language;

namespace ParkingTracker.App.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IPhoneLocales"/> of the phone over the locale list of Android (API 24 and later, the minimum of the app), which
///              holds every language the user set in the system settings, most preferred first. It needs no instance of the app, so the
///              application object can use it before the host is built.
/// </summary>
/// <remarks>
/// This class depends on Android, so it cannot be unit-tested on a PC; the emulator test covers it (docs/architecture.md, section 6.3).
/// </remarks>
public sealed class AndroidPhoneLocales : IPhoneLocales
{
	#region Constants
	/// <summary>
	/// The character that separates the tags in the text the locale list gives.
	/// </summary>
	private const char TagSeparator = ',';
	#endregion

	#region IPhoneLocales Implementation
	/// <inheritdoc />
	public IReadOnlyList<string> PreferredTags()
	{
		var tags = LocaleList.Default?.ToLanguageTags();
		return string.IsNullOrWhiteSpace(tags) ? [] : tags.Split(TagSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}
	#endregion
}
