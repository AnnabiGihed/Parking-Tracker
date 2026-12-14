using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using ParkingTracker.ViewModels.Features.AccountResources;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Deletes the driver's data that the phone still holds after the server confirmed the move (ADR-0043 section 6): the device
///              database with its journal files, its key in the secure storage, the card of the earlier versions in the secure storage and the
///              old keys in the preferences (the card, car and timer, and the appearance, navigation app and map layers that the move sent to the server), the copy of the client configuration that the earlier release cached in the preferences
///              (<c>pt.clientConfig</c>; the cache is gone, so the key would sit there for good), and the web storage of the first version (its <c>localStorage</c> held the card, the
///              car and the timer). The web storage goes through <c>Android.Webkit.WebStorage.Instance.DeleteAllData()</c>, the documented way to clear
///              the JavaScript storage of the app's web views on the main thread; the files of the web view are not deleted by hand, because the
///              app's own web view lives in the same folder. The deletion is idempotent. It does not touch the language, the alerts switch, the
///              welcome mark, the snooze, the owner binding, the marker of the move itself or the markers of the two earlier migrations
///              (<c>pt.migration</c>, <c>pt.migrationAttempts</c>, <c>pt.dbMigration</c>, <c>pt.dbMigrationAttempts</c>): they stay so that a
///              migration never runs again on a phone whose data was moved.
/// </summary>
public sealed partial class LocalDataRemover : ILocalDataRemover
{
	#region Constants
	/// <summary>
	/// The key under which the earlier release cached the client configuration in the preferences. The cache class was removed with
	/// ADR-0043 step 6, so nothing writes or reads the key any more and only this deletion can clear it.
	/// </summary>
	private const string RemovedClientConfigCacheKey = "pt.clientConfig";
	#endregion

	#region Static Instances
	/// <summary>
	/// The suffixes of the journal files that SQLite keeps next to the database.
	/// </summary>
	private static readonly string[] JournalSuffixes = ["-wal", "-shm", "-journal"];

	/// <summary>
	/// The keys of the earlier versions in the preferences; the migration markers are not among them on purpose.
	/// </summary>
	private static readonly string[] PreferenceKeys =
	[
		SettingsJson.CardKey,
		SettingsJson.CarKey,
		SettingsJson.TimerKey,
		SettingsJson.AppearanceKey,
		SettingsJson.NavigationAppKey,
		SettingsJson.LayersKey,
		RemovedClientConfigCacheKey,
	];
	#endregion

	#region Fields
	/// <summary>
	/// The path of the device database.
	/// </summary>
	private readonly string databasePath;

	/// <summary>
	/// The encrypted storage that held the card of the earlier versions.
	/// </summary>
	private readonly IKeyValueStorage secure;

	/// <summary>
	/// The preferences.
	/// </summary>
	private readonly IKeyValueStorage plain;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<LocalDataRemover> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="LocalDataRemover"/> class.
	/// </summary>
	/// <param name="databasePath">The path of the device database.</param>
	/// <param name="secure">The encrypted storage that held the card of the earlier versions.</param>
	/// <param name="plain">The preferences.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public LocalDataRemover(string databasePath, IKeyValueStorage secure, IKeyValueStorage plain, ILogger<LocalDataRemover> logger)
	{
		ArgumentException.ThrowIfNullOrEmpty(databasePath);
		ArgumentNullException.ThrowIfNull(secure);
		ArgumentNullException.ThrowIfNull(plain);
		ArgumentNullException.ThrowIfNull(logger);
		this.databasePath = databasePath;
		this.secure = secure;
		this.plain = plain;
		this.logger = logger;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a file that could not be deleted.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "A local data file could not be deleted; the deletion is repeated at the next sync")]
	private static partial void LogNotDeleted(ILogger logger, Exception exception);
	#endregion

	#region ILocalDataRemover Implementation
	/// <inheritdoc />
	public async Task<bool> RemoveAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			DeleteFile(databasePath);
			foreach (var suffix in JournalSuffixes)
			{
				DeleteFile(databasePath + suffix);
			}

			SecureStorage.Default.Remove(SecureStorageDeviceKeyStore.StorageKey);
			await MainThread.InvokeOnMainThreadAsync(() => Android.Webkit.WebStorage.Instance?.DeleteAllData()).ConfigureAwait(false);
			await secure.DeleteAsync(SettingsJson.CardKey).ConfigureAwait(false);
			foreach (var key in PreferenceKeys)
			{
				cancellationToken.ThrowIfCancellationRequested();
				await plain.DeleteAsync(key).ConfigureAwait(false);
			}

			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			LogNotDeleted(logger, exception);
			return false;
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Deletes a file; a file that does not exist is already gone.
	/// </summary>
	/// <param name="path">The path.</param>
	private static void DeleteFile(string path)
	{
		if (File.Exists(path))
		{
			File.Delete(path);
		}
	}
	#endregion
}
