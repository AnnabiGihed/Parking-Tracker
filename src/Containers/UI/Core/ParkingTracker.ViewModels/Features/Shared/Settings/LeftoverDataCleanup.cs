using Microsoft.Extensions.Logging;

namespace ParkingTracker.ViewModels.Features.Shared.Settings;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Deletes, once, the driver's data that earlier releases kept on the phone (ADR-0043 section 6). The phone keeps no such data
///              now, so nothing reads it and nothing moves it to the server: this removes the device database with its journal files, its key
///              in the secure storage and the web storage of the first version (through <see cref="ILeftoverPlatformData"/>), the card of the
///              earlier versions in the secure storage, and the old keys in the preferences (the card, car and timer, the appearance, navigation
///              app and map layers, the cached client configuration, and the markers of the old migrations and of the move). It runs at every
///              start until it succeeded once; a success is recorded under <see cref="MarkerKey"/>, so a phone does the work once and a new
///              install pays one preference read. It deletes only when the move of the data to the server is recorded (the preference
///              <see cref="MoveMarkerKey"/> ends with <see cref="MovedSuffix"/>, written by the release that ran the move): without it the
///              data is kept, because an older build can still recover it, and a later start cleans up once the move ran. The move marker is
///              deleted last, after <see cref="MarkerKey"/> is written, so a start that is killed in between finishes at the next one. A failure
///              is logged and tried again at the next start. It never touches the language, the alerts switch, the welcome mark or the snooze,
///              which are device state.
/// </summary>
public sealed partial class LeftoverDataCleanup
{
	#region Constants
	/// <summary>
	/// The preferences key that records that the leftover data was deleted.
	/// </summary>
	public const string MarkerKey = "pt.leftoverRemoved";

	/// <summary>
	/// The key of the card of the earlier versions in the secure storage.
	/// </summary>
	public const string SecureCardKey = "pt.card";

	/// <summary>
	/// The preferences key under which the release that ran the move recorded it, as <c>&lt;owner&gt;:deleted</c> once the data was moved and deleted.
	/// </summary>
	public const string MoveMarkerKey = "pt.accountMove";

	/// <summary>
	/// The end of the value of <see cref="MoveMarkerKey"/> that says the move ran and the data on the phone is no longer needed.
	/// </summary>
	public const string MovedSuffix = ":deleted";
	#endregion

	#region Static Instances
	/// <summary>
	/// The keys that earlier releases wrote to the preferences and that no release reads any more.
	/// </summary>
	public static readonly IReadOnlyList<string> PreferenceKeys =
	[
		"pt.card",
		"pt.car",
		"pt.timer",
		"pt.appearance",
		"pt.navigationApp",
		"pt.layers",
		"pt.clientConfig",
		"pt.migration",
		"pt.migrationAttempts",
		"pt.dbMigration",
		"pt.dbMigrationAttempts",
		"pt.accountMove",
	];
	#endregion

	#region Fields
	/// <summary>
	/// The platform data: the database files, its key and the web storage.
	/// </summary>
	private readonly ILeftoverPlatformData platform;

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
	private readonly ILogger<LeftoverDataCleanup> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="LeftoverDataCleanup"/> class.
	/// </summary>
	/// <param name="platform">The platform data: the database files, its key and the web storage.</param>
	/// <param name="secure">The encrypted storage that held the card of the earlier versions.</param>
	/// <param name="plain">The preferences.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public LeftoverDataCleanup(ILeftoverPlatformData platform, IKeyValueStorage secure, IKeyValueStorage plain, ILogger<LeftoverDataCleanup> logger)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(secure);
		ArgumentNullException.ThrowIfNull(plain);
		ArgumentNullException.ThrowIfNull(logger);
		this.platform = platform;
		this.secure = secure;
		this.plain = plain;
		this.logger = logger;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that the leftover data could not be deleted completely.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Leftover data of an earlier release could not be deleted completely; it is tried again at the next start")]
	private static partial void LogNotDeleted(ILogger logger);

	/// <summary>
	/// Logs that the leftover data failed with an unexpected error.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Deleting the leftover data of an earlier release failed; it is tried again at the next start")]
	private static partial void LogFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that the leftover data is kept because the move to the server is not recorded.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Leftover data of an earlier release is kept: the move of the data to the server is not recorded")]
	private static partial void LogKept(ILogger logger);
	#endregion

	#region Public Methods
	/// <summary>
	/// Deletes the leftover data unless an earlier start already did.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task with <see langword="true"/> when the data is gone (now or before), <see langword="false"/> when it was kept or a deletion failed; both are tried again at the next start.</returns>
	public async Task<bool> RunAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			return await RemoveOnceAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			LogFailed(logger, exception);
			return false;
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Deletes the leftover data when the move is recorded and no earlier start did it.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task with <see langword="true"/> when the data is gone, <see langword="false"/> when it was kept or a deletion failed.</returns>
	private async Task<bool> RemoveOnceAsync(CancellationToken cancellationToken)
	{
		if (!string.IsNullOrEmpty(await plain.ReadAsync(MarkerKey).ConfigureAwait(false)))
		{
			// A start that was killed after the marker and before the last deletion finishes here; deleting a missing key is a no-op.
			await plain.DeleteAsync(MoveMarkerKey).ConfigureAwait(false);
			return true;
		}

		var move = await plain.ReadAsync(MoveMarkerKey).ConfigureAwait(false);
		if (move is null || !move.EndsWith(MovedSuffix, StringComparison.Ordinal))
		{
			LogKept(logger);
			return false;
		}

		if (!await platform.RemoveAsync(cancellationToken).ConfigureAwait(false))
		{
			LogNotDeleted(logger);
			return false;
		}

		await secure.DeleteAsync(SecureCardKey).ConfigureAwait(false);
		foreach (var key in PreferenceKeys)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (!string.Equals(key, MoveMarkerKey, StringComparison.Ordinal))
			{
				await plain.DeleteAsync(key).ConfigureAwait(false);
			}
		}

		// The move marker is the proof that deleting is allowed, so it goes last.
		await plain.WriteAsync(MarkerKey, "true").ConfigureAwait(false);
		await plain.DeleteAsync(MoveMarkerKey).ConfigureAwait(false);
		return true;
	}
	#endregion
}
