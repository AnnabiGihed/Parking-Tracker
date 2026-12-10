using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.ViewModels.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Chooses the language of the app from the languages of the phone when the user has not chosen one: the first language of the
///              phone's list that the app offers, else the default (ADR-0044, section 3). Only the language counts, not the region, so
///              <c>nl-BE</c> and <c>nl-NL</c> are both Dutch.
/// </summary>
public static class PhoneLanguage
{
	#region Static Instances
	/// <summary>
	/// The characters that end the language part of a tag: <c>nl-BE</c> and <c>nl_BE</c> are both written by Android.
	/// </summary>
	private static readonly char[] TagSeparators = ['-', '_'];
	#endregion

	#region Public Methods
	/// <summary>
	/// Finds the first offered language in the list of the phone.
	/// </summary>
	/// <param name="locales">The languages of the phone.</param>
	/// <returns>The first language of the list that the app offers, or <see cref="AppLanguage.Default"/> when none is offered.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="locales"/> is <see langword="null"/>.</exception>
	public static AppLanguage Default(IPhoneLocales locales)
	{
		ArgumentNullException.ThrowIfNull(locales);
		foreach (var tag in locales.PreferredTags())
		{
			var parsed = AppLanguage.Parse(tag.Split(TagSeparators)[0]);
			if (parsed.IsSuccess)
			{
				return parsed.Value;
			}
		}

		return AppLanguage.Default;
	}
	#endregion
}
