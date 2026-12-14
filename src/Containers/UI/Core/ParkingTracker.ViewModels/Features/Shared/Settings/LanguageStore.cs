using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.ViewModels.Features.Shared.Settings;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Keeps the language of the app as its two-letter code under <see cref="SettingsJson.LanguageKey"/> in the plain preferences. The
///              value is written as the bare code so that the Android host can read it with the platform preferences before MAUI is ready.
/// </summary>
public sealed class LanguageStore : ILanguageStore
{
	#region Fields
	/// <summary>
	/// The plain storage that holds the code.
	/// </summary>
	private readonly IKeyValueStorage storage;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="LanguageStore"/> class.
	/// </summary>
	/// <param name="storage">The plain storage that holds the code.</param>
	/// <exception cref="ArgumentNullException"><paramref name="storage"/> is <see langword="null"/>.</exception>
	public LanguageStore(IKeyValueStorage storage)
	{
		ArgumentNullException.ThrowIfNull(storage);
		this.storage = storage;
	}
	#endregion

	#region ILanguageStore Implementation
	/// <inheritdoc />
	public async Task<AppLanguage?> ReadAsync()
	{
		var code = await storage.ReadAsync(SettingsJson.LanguageKey).ConfigureAwait(false);
		var parsed = AppLanguage.Parse(code);
		return parsed.IsSuccess ? parsed.Value : null;
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="language"/> is <see langword="null"/>.</exception>
	public Task SaveAsync(AppLanguage language)
	{
		ArgumentNullException.ThrowIfNull(language);
		return storage.WriteAsync(SettingsJson.LanguageKey, language.Code);
	}
	#endregion
}
