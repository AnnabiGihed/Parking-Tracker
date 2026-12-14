using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.ViewModels.Features.Shared.Settings;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The copy of the language of the app that the phone keeps (ADR-0044, section 3): a cache of the language of the account, not
///              a second source of truth. It is written only from the answer of the server, or from the default before a sign-in, and read
///              when the process starts, so that the first screen, a notification and an alarm come in the right language without a network.
/// </summary>
public interface ILanguageStore
{
	#region Methods
	/// <summary>
	/// Reads the kept language.
	/// </summary>
	/// <returns>A task with the language, or <see langword="null"/> when none is kept or the kept value is not an offered language.</returns>
	Task<AppLanguage?> ReadAsync();

	/// <summary>
	/// Keeps a language, replacing the kept one.
	/// </summary>
	/// <param name="language">The language to keep.</param>
	/// <returns>A task that completes when the language is kept.</returns>
	Task SaveAsync(AppLanguage language);
	#endregion
}
