using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Services;

namespace ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A client configuration in memory for tests: it starts as <see cref="ClientConfigSnapshot.Default"/> (or the snapshot it is
///              given), never calls a server and counts nothing, so that a test of a source client sets the mode and the maximum ages directly.
/// </summary>
public sealed class DefaultClientConfigProvider : IClientConfigProvider
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DefaultClientConfigProvider"/> class with the default configuration.
	/// </summary>
	public DefaultClientConfigProvider()
		: this(ClientConfigSnapshot.Default)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DefaultClientConfigProvider"/> class.
	/// </summary>
	/// <param name="current">The configuration in force.</param>
	public DefaultClientConfigProvider(ClientConfigSnapshot current)
	{
		Current = current;
	}
	#endregion

	#region Events
	/// <inheritdoc />
	public event EventHandler? Changed;
	#endregion

	#region Properties
	/// <inheritdoc />
	public ClientConfigSnapshot Current { get; private set; }

	/// <inheritdoc />
	public bool IsLoaded { get; private set; }

	/// <inheritdoc />
	public bool IsUpdateRequired => MinimumVersionRule.IsUpdateRequired(new Version(1, 0, 0), Current.MinimumAppVersion);
	#endregion

	#region IClientConfigProvider Implementation
	/// <inheritdoc />
	public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

	/// <inheritdoc />
	public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

	/// <inheritdoc />
	public void Pin(ClientConfigSnapshot snapshot)
	{
		Current = snapshot;
		IsLoaded = true;
		Changed?.Invoke(this, EventArgs.Empty);
	}
	#endregion
}
