using ParkingTracker.Application.Features.ClientConfig.Services;

namespace ParkingTracker.Application.Features.ClientConfig.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the configuration the server gives the phone (architecture 5.9): the minimum app version
///              and the maximum ages. <see cref="Current"/> always has a value, so the engine never waits for the network: it starts
///              from the built-in default, and a refresh replaces it. A refresh that fails keeps what
///              the phone has; a value that fails the checks of <see cref="MinimumVersionRule"/> is never used or kept.
/// </summary>
public interface IClientConfigProvider
{
	#region Properties
	/// <summary>
	/// Gets the configuration in force now.
	/// </summary>
	ClientConfigSnapshot Current { get; }

	/// <summary>
	/// Gets a value indicating whether an answer of the server (or a pinned configuration) was ever taken, so that <see cref="Current"/> is not only
	/// the built-in default. A run that no screen started, such as the detection service, reads <see langword="false"/> until someone refreshes.
	/// </summary>
	bool IsLoaded { get; }

	/// <summary>
	/// Gets a value indicating whether this app is older than the minimum version of <see cref="Current"/>, so that it must be updated.
	/// </summary>
	bool IsUpdateRequired { get; }
	#endregion

	#region Methods
	/// <summary>
	/// Loads the copy kept on the phone, once; later calls do nothing. A copy that cannot be read leaves the built-in default.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when the copy was loaded or found unusable.</returns>
	Task InitializeAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Asks the server for the configuration of the signed-in user and, when the answer passes the checks, uses and keeps it. Any failure
	/// keeps the configuration in force; none is thrown, except the cancellation by the caller.
	/// </summary>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task that completes when the answer was applied or dropped.</returns>
	Task RefreshAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Replaces the configuration in force for the rest of the run, without keeping it and without asking the server again. The emulator
	/// test uses it; no screen does.
	/// </summary>
	/// <param name="snapshot">The configuration to use.</param>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	void Pin(ClientConfigSnapshot snapshot);
	#endregion

	#region Events
	/// <summary>
	/// Occurs when <see cref="Current"/> was replaced; it can be raised from any thread.
	/// </summary>
	event EventHandler? Changed;
	#endregion
}
