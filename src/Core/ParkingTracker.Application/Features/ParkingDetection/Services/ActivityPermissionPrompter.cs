using ParkingTracker.Application.Features.ParkingDetection.Abstractions;

namespace ParkingTracker.Application.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Asks for the "Physical activity" permission once for a user whose parking alerts are on by default and who was never
///              asked (ADR-0033), because the question otherwise only comes when the user switches the alerts on. It asks only while
///              the alerts run (so the background location is granted) and the app is on screen, and never again after the question
///              was shown, whatever the answer was.
/// </summary>
public sealed class ActivityPermissionPrompter : IDisposable
{
	#region Fields
	/// <summary>
	/// The permission of the device.
	/// </summary>
	private readonly IActivityRecognitionPermissions permissions;

	/// <summary>
	/// Tells whether the app is on screen.
	/// </summary>
	private readonly IAppVisibility visibility;

	/// <summary>
	/// The background service of the parking alerts, which is restarted after a grant so that it registers the activity transitions.
	/// </summary>
	private readonly IParkingWatchService service;

	/// <summary>
	/// Starts the service again after a grant, when the alerts are on and the location is allowed.
	/// </summary>
	private readonly IParkingAlertCoordinator coordinator;

	/// <summary>
	/// Lets one question at a time run, so that the start and the return of the app cannot both ask.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ActivityPermissionPrompter"/> class.
	/// </summary>
	/// <param name="permissions">The permission of the device.</param>
	/// <param name="visibility">Tells whether the app is on screen.</param>
	/// <param name="service">The background service of the parking alerts.</param>
	/// <param name="coordinator">Starts the service again after a grant.</param>
	public ActivityPermissionPrompter(IActivityRecognitionPermissions permissions, IAppVisibility visibility, IParkingWatchService service, IParkingAlertCoordinator coordinator)
	{
		ArgumentNullException.ThrowIfNull(permissions);
		ArgumentNullException.ThrowIfNull(visibility);
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(coordinator);
		this.permissions = permissions;
		this.visibility = visibility;
		this.service = service;
		this.coordinator = coordinator;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Asks for the permission when the alerts run, the app is on screen and the user was never asked; after a grant the service starts
	/// again, so that the activity transitions are registered now.
	/// </summary>
	/// <param name="alertsRunning">Whether the parking alert service runs, which means the alerts are on and the location is allowed.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when the question was shown.</returns>
	public async Task<bool> AskOnceAsync(bool alertsRunning, CancellationToken cancellationToken = default)
	{
		if (!alertsRunning || !visibility.IsVisible)
		{
			return false;
		}

		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (await permissions.WasAskedAsync(cancellationToken).ConfigureAwait(false) || await permissions.IsGrantedAsync(cancellationToken).ConfigureAwait(false))
			{
				return false;
			}

			var granted = await permissions.RequestAsync(cancellationToken).ConfigureAwait(false);
			if (granted)
			{
				// The running session registered no transitions; a new one reads the grant.
				await service.StopAsync(cancellationToken).ConfigureAwait(false);
				await coordinator.ApplyAsync(cancellationToken).ConfigureAwait(false);
			}

			return true;
		}
		finally
		{
			gate.Release();
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		gate.Dispose();
	}
	#endregion
}
