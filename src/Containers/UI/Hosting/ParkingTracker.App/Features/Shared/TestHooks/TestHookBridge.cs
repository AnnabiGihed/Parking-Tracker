#if TEST_HOOKS
using Microsoft.JSInterop;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Features.Shared.Settings.Database;
using ParkingTracker.ViewModels.Features.Shared.Settings.Legacy;
using ParkingTracker.ViewModels.Features.Shared.TestHooks;

namespace ParkingTracker.App.Features.Shared.TestHooks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The <c>[JSInvokable]</c> face of <see cref="TestHookService"/>, called through <c>window.ptTest</c> (see
///              <see cref="TestHookScript"/>, which lists the same names). It only forwards; the logic is in the tested service. The
///              csproj leaves this file out of a build made without <c>-p:EnableTestHooks=true</c>.
/// </summary>
public sealed class TestHookBridge
{
	#region Fields
	/// <summary>
	/// The service that does the work.
	/// </summary>
	private readonly TestHookService hooks;

	/// <summary>
	/// The migration of the saved data of the previous version.
	/// </summary>
	private readonly LegacyDataMigration migration;

	/// <summary>
	/// The move of the card, car and timer into the device database.
	/// </summary>
	private readonly SettingsToDatabaseMigration databaseMigration;

	/// <summary>
	/// The parking detection hooks: inject an activity transition and read the detector state.
	/// </summary>
	private readonly ParkingDetectionHooks parking;

	/// <summary>
	/// The session and data source hooks.
	/// </summary>
	private readonly SessionTestHooks session;

	/// <summary>
	/// The language of the app, which the language hook changes without the server.
	/// </summary>
	private readonly LanguageViewModel language;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="TestHookBridge"/> class.
	/// </summary>
	/// <param name="hooks">The service that does the work.</param>
	/// <param name="migration">The migration of the saved data of the previous version.</param>
	/// <param name="databaseMigration">The move of the card, car and timer into the device database.</param>
	/// <param name="parking">The parking detection hooks.</param>
	/// <param name="session">The session and data source hooks.</param>
	/// <param name="language">The language of the app.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public TestHookBridge(TestHookService hooks, LegacyDataMigration migration, SettingsToDatabaseMigration databaseMigration, ParkingDetectionHooks parking, SessionTestHooks session, LanguageViewModel language)
	{
		ArgumentNullException.ThrowIfNull(language);
		this.language = language;
		ArgumentNullException.ThrowIfNull(parking);
		ArgumentNullException.ThrowIfNull(session);
		this.parking = parking;
		this.session = session;
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(migration);
		ArgumentNullException.ThrowIfNull(databaseMigration);
		this.hooks = hooks;
		this.migration = migration;
		this.databaseMigration = databaseMigration;
	}
	#endregion

	#region Hooks
	/// <summary>
	/// Saves a card given as the JSON of <c>pt.card</c>.
	/// </summary>
	/// <param name="json">The card JSON.</param>
	/// <returns>A task that completes when the card is saved.</returns>
	[JSInvokable("SetCard")]
	public Task SetCard(string json) => hooks.SetCardAsync(json);

	/// <summary>
	/// Reads the saved card as the JSON of <c>pt.card</c>.
	/// </summary>
	/// <returns>A task with the JSON, or <see langword="null"/> when none is saved.</returns>
	[JSInvokable("GetCard")]
	public Task<string?> GetCard() => hooks.GetCardAsync();

	/// <summary>
	/// Decides a place.
	/// </summary>
	/// <param name="latitude">Degrees north.</param>
	/// <param name="longitude">Degrees east.</param>
	/// <param name="accuracyMetres">The accuracy in metres, or <see langword="null"/>.</param>
	/// <returns>The answer.</returns>
	[JSInvokable("Decide")]
	public Task<DecisionAnswer> Decide(double latitude, double longitude, double? accuracyMetres) => hooks.DecideAsync(latitude, longitude, accuracyMetres);

	/// <summary>
	/// Searches the nearest spots where the card works.
	/// </summary>
	/// <param name="latitude">Degrees north.</param>
	/// <param name="longitude">Degrees east.</param>
	/// <param name="count">How many spots at most.</param>
	/// <returns>The spots, nearest first.</returns>
	[JSInvokable("FreeSpots")]
	public Task<IReadOnlyList<FreeSpotAnswer>> FreeSpots(double latitude, double longitude, int count) => hooks.FreeSpotsAsync(latitude, longitude, count);

	/// <summary>
	/// Reads the outcome of the official-list check.
	/// </summary>
	/// <returns>The state and problem.</returns>
	[JSInvokable("OfficialList")]
	public Task<OfficialListAnswer> OfficialList() => hooks.OfficialListAsync();

	/// <summary>
	/// Reads the permissions and the connection.
	/// </summary>
	/// <returns>The platform state.</returns>
	[JSInvokable("PlatformStatus")]
	public Task<PlatformAnswer> PlatformStatus() => hooks.PlatformStatusAsync();

	/// <summary>
	/// Starts a parking timer of the given length in minutes, below the 5-minute minimum of the form.
	/// </summary>
	/// <param name="minutes">The length in minutes, at least 1.</param>
	/// <returns>A task with <see langword="true"/> when the timer started.</returns>
	[JSInvokable("StartTimer")]
	public Task<bool> StartTimer(int minutes) => hooks.StartTimerAsync(minutes);

	/// <summary>
	/// Reads the card fields in a text, as the scan does after the photo was recognised.
	/// </summary>
	/// <param name="text">The text to read.</param>
	/// <returns>The fields that were found.</returns>
	[JSInvokable("ParseCardText")]
	public Task<CardTextAnswer> ParseCardText(string text) => hooks.ParseCardTextAsync(text);

	/// <summary>
	/// Fills the memory copy of the reference data from the JSON of the API answer, because the session of the emulator test is a dummy one.
	/// </summary>
	/// <param name="json">The body of <c>GET /api/v1/reference-data</c>.</param>
	[JSInvokable("SeedReferenceData")]
	public void SeedReferenceData(string json) => hooks.SeedReferenceData(json);

	/// <summary>
	/// Reads the saved parked car as the JSON of <c>pt.car</c>.
	/// </summary>
	/// <returns>A task with the JSON, or <see langword="null"/> when none is saved.</returns>
	[JSInvokable("GetCar")]
	public Task<string?> GetCar() => hooks.GetCarAsync();

	/// <summary>
	/// Reads the marker <c>pt.migration</c> that records the outcome of the migration of the previous version's data.
	/// </summary>
	/// <returns>A task with the JSON of the marker, or <see langword="null"/> when none is saved.</returns>
	[JSInvokable("Migration")]
	public Task<string?> Migration() => migration.ReadMarkerAsync();

	/// <summary>
	/// Reads the marker <c>pt.dbMigration</c> that records the outcome of the move of the card, car and timer into the device database.
	/// </summary>
	/// <returns>A task with the JSON of the marker, or <see langword="null"/> while the move has not finished.</returns>
	[JSInvokable("DbMigration")]
	public Task<string?> DbMigration() => databaseMigration.ReadMarkerAsync();

	/// <summary>
	/// Hands an activity transition that happened now to the parking detection.
	/// </summary>
	/// <param name="activity">The activity: InVehicle, OnBicycle, Walking, Running or Still.</param>
	/// <param name="entered">Whether the activity started or ended.</param>
	/// <returns>The state of the parking detection after it.</returns>
	[JSInvokable("InjectTransition")]
	public ParkingStateAnswer InjectTransition(string activity, bool entered) => parking.InjectTransition(activity, entered);

	/// <summary>
	/// Reads the mode of the background service and what the parking detector knows and waits for.
	/// </summary>
	/// <returns>The state of the parking detection.</returns>
	[JSInvokable("ParkingState")]
	public ParkingStateAnswer ParkingState() => parking.ParkingState();

	/// <summary>
	/// Reads what the main screen holds: tracking, position, headline and busy state.
	/// </summary>
	/// <returns>The state of the screen.</returns>
	[JSInvokable("ScreenState")]
	public ScreenStateAnswer ScreenState() => hooks.ScreenState();

	/// <summary>
	/// Stores a made-up session, so that the gate of the app passes.
	/// </summary>
	/// <returns>A task that completes when the session is stored.</returns>
	[JSInvokable("SeedSession")]
	public Task SeedSession() => session.SeedSessionAsync();

	/// <summary>
	/// Deletes the session, so that the app shows the sign-in screen.
	/// </summary>
	/// <returns>A task that completes when the session is gone.</returns>
	[JSInvokable("ClearSession")]
	public Task ClearSession() => session.ClearSessionAsync();

	/// <summary>
	/// Pins the data source mode and the minimum version.
	/// </summary>
	/// <param name="config">The mode and the minimum version.</param>
	[JSInvokable("SetClientConfig")]
	public void SetClientConfig(ClientConfigPin config)
	{
		ArgumentNullException.ThrowIfNull(config);
		session.SetClientConfig(config.Mode, config.MinimumAppVersion);
	}

	/// <summary>
	/// Keeps and applies a language without asking the server, so that the emulator test can change the language of a made-up session.
	/// </summary>
	/// <param name="code">The two-letter code: <c>en</c>, <c>fr</c> or <c>nl</c>.</param>
	/// <returns>A task that completes when the language is kept and applied; the page loads again after it.</returns>
	/// <exception cref="ArgumentException"><paramref name="code"/> is not an offered language.</exception>
	[JSInvokable("SetLanguage")]
	public Task SetLanguage(string code)
	{
		var parsed = AppLanguage.Parse(code);
		return parsed.IsFailure ? throw new ArgumentException("The code is not an offered language.", nameof(code)) : language.ApplyLocallyAsync(parsed.Value);
	}

	/// <summary>
	/// Reads which path answered the latest decisions.
	/// </summary>
	/// <returns>The entries, oldest first.</returns>
	[JSInvokable("DataSourceLog")]
	public IReadOnlyList<string> DataSourceLog() => session.DataSourceLog();
	#endregion
}
#endif
