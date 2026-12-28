using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.ViewModels.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What only the phone can do when the language changes while the app runs (ADR-0044, section 3): switch the culture of the
///              process, give the notification channels their new names, show the permanent notice again and plan the timer reminders
///              and the alerts before the paid hours again. The reload of the screens is not here; the shell does it when <see cref="LanguageViewModel.LanguageApplied"/> is raised.
/// </summary>
public interface ILanguageApplier
{
	#region Methods
	/// <summary>
	/// Makes the phone use a language from now on.
	/// </summary>
	/// <param name="language">The language to use.</param>
	/// <returns>A task that completes when the culture and the notifications use the language.</returns>
	Task ApplyAsync(AppLanguage language);
	#endregion
}
