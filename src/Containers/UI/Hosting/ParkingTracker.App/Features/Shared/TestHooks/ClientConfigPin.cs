#if TEST_HOOKS
namespace ParkingTracker.App.Features.Shared.TestHooks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The argument of the <c>setClientConfig</c> hook, as the emulator test writes it in JavaScript:
///              <c>{ mode: 'ApiWithUpstreamFallback', minimumAppVersion: '99.0.0' }</c>.
/// </summary>
/// <param name="Mode">The name of a data source mode.</param>
/// <param name="MinimumAppVersion">The minimum app version, or <see langword="null"/> for none.</param>
public sealed record ClientConfigPin(string? Mode, string? MinimumAppVersion);
#endif
