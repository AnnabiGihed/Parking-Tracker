#if TEST_HOOKS
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;

namespace ParkingTracker.App.Features.Shared.TestHooks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The hooks of the emulator test that drive the mandatory sign-in (stage S9): store a made-up
///              session so that the gate passes, delete it and pin the minimum version. A made-up session is refused by the real API. The csproj leaves
///              this file out of a build made without <c>-p:EnableTestHooks=true</c>, so that the names of these hooks, <c>seedSession</c>
///              first among them, exist in no released app; the CI checks that.
/// </summary>
public sealed class SessionTestHooks
{
	#region Constants
	/// <summary>
	/// The access token of the made-up session; the API does not know it.
	/// </summary>
	public const string DummyAccessToken = "test-hook-access-token";

	/// <summary>
	/// The refresh token of the made-up session; the API does not know it.
	/// </summary>
	public const string DummyRefreshToken = "test-hook-refresh-token";
	#endregion

	#region Static Instances
	/// <summary>
	/// The hooks: the name the test calls on <c>window.ptTest</c> and the name of the <c>[JSInvokable]</c> method of <see cref="TestHookBridge"/> behind it.
	/// </summary>
	public static readonly IReadOnlyList<(string JsName, string DotNetName)> Hooks =
	[
		("seedSession", "SeedSession"),
		("clearSession", "ClearSession"),
		("setClientConfig", "SetClientConfig"),
		("setLanguage", "SetLanguage"),
	];
	#endregion

	#region Fields
	/// <summary>
	/// Where the session tokens are kept.
	/// </summary>
	private readonly ISessionTokenStore store;

	/// <summary>
	/// The configuration the hook pins.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// The clock that sets the expiry of the made-up access token.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SessionTestHooks"/> class.
	/// </summary>
	/// <param name="store">Where the session tokens are kept.</param>
	/// <param name="config">The configuration the hook pins.</param>
	/// <param name="clock">The clock that sets the expiry of the made-up access token.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public SessionTestHooks(ISessionTokenStore store, IClientConfigProvider config, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(clock);
		this.store = store;
		this.config = config;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Stores a made-up session, so that the gate of the app passes. The session is valid for a day by the phone's clock.
	/// </summary>
	/// <returns>A task that completes when the tokens are saved.</returns>
	public Task SeedSessionAsync()
	{
		return store.SaveAsync(new SessionTokens(DummyAccessToken, clock.GetUtcNow().AddDays(1), DummyRefreshToken));
	}

	/// <summary>
	/// Deletes the session, so that the app shows the sign-in screen.
	/// </summary>
	/// <returns>A task that completes when the tokens are gone.</returns>
	public Task ClearSessionAsync() => store.ClearAsync();

	/// <summary>
	/// Pins the minimum version for the rest of the run, ignoring the server. The maximum ages stay those of the freshness policy.
	/// </summary>
	/// <param name="minimumAppVersion">The minimum version, for example <c>99.0.0</c>; <see langword="null"/> or empty for none.</param>
	/// <exception cref="ArgumentException"><paramref name="minimumAppVersion"/> is not a version.</exception>
	public void SetClientConfig(string? minimumAppVersion)
	{
		var minimum = new Version(0, 0, 0);
		if (!string.IsNullOrWhiteSpace(minimumAppVersion) && !Version.TryParse(minimumAppVersion, out minimum))
		{
			throw new ArgumentException("The minimum version is not a version.", nameof(minimumAppVersion));
		}

		config.Pin(new ClientConfigSnapshot(minimum, ClientConfigSnapshot.Default.MaximumAges));
	}
	#endregion
}
#endif
