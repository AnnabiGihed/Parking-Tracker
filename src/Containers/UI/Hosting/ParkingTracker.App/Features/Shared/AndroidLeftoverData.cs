using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ILeftoverPlatformData"/> of the phone (ADR-0043 section 6): it deletes the device database file of the earlier
///              releases with the journal files that SQLite kept next to it, the key of its fields in the secure storage, and the web storage of
///              the first version (its <c>localStorage</c> held the card, the car and the timer). The web storage goes through
///              <c>Android.Webkit.WebStorage.Instance.DeleteAllData()</c>, the documented way to clear the JavaScript storage of the app's web
///              views on the main thread; the files of the web view are not deleted by hand, because the app's own web view lives in the same
///              folder. The deletion is idempotent.
/// </summary>
public sealed partial class AndroidLeftoverData : ILeftoverPlatformData
{
	#region Constants
	/// <summary>
	/// The name of the database file that earlier releases kept in <see cref="FileSystem.AppDataDirectory"/>.
	/// </summary>
	private const string DatabaseFileName = "parkingtracker.db";

	/// <summary>
	/// The key under which earlier releases kept the encryption key of the database fields in the secure storage.
	/// </summary>
	private const string DatabaseKeyName = "pt.dbKey";
	#endregion

	#region Static Instances
	/// <summary>
	/// The suffixes of the journal files that SQLite keeps next to the database.
	/// </summary>
	private static readonly string[] JournalSuffixes = ["-wal", "-shm", "-journal"];
	#endregion

	#region Fields
	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<AndroidLeftoverData> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AndroidLeftoverData"/> class.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException"><paramref name="logger"/> is <see langword="null"/>.</exception>
	public AndroidLeftoverData(ILogger<AndroidLeftoverData> logger)
	{
		ArgumentNullException.ThrowIfNull(logger);
		this.logger = logger;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a file that could not be deleted.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "A leftover data file could not be deleted")]
	private static partial void LogNotDeleted(ILogger logger, Exception exception);
	#endregion

	#region ILeftoverPlatformData Implementation
	/// <inheritdoc />
	public async Task<bool> RemoveAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			var databasePath = Path.Combine(FileSystem.AppDataDirectory, DatabaseFileName);
			DeleteFile(databasePath);
			foreach (var suffix in JournalSuffixes)
			{
				DeleteFile(databasePath + suffix);
			}

			SecureStorage.Default.Remove(DatabaseKeyName);
			await MainThread.InvokeOnMainThreadAsync(() => Android.Webkit.WebStorage.Instance?.DeleteAllData()).ConfigureAwait(false);
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException or Java.Security.GeneralSecurityException)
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
