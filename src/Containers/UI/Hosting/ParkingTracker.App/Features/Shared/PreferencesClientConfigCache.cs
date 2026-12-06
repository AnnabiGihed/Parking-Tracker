using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IClientConfigCache"/> over the plain preferences of the app (<see cref="PreferencesValueStorage"/>): the last
///              good answer of <c>GET client-config</c> holds a mode, a version and ages, nothing secret and nothing of the user.
/// </summary>
public sealed class PreferencesClientConfigCache : IClientConfigCache
{
	#region Constants
	/// <summary>
	/// The key of the kept answer.
	/// </summary>
	public const string Key = "pt.clientConfig";
	#endregion

	#region Fields
	/// <summary>
	/// The preferences.
	/// </summary>
	private readonly IKeyValueStorage storage;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PreferencesClientConfigCache"/> class.
	/// </summary>
	/// <param name="storage">The preferences.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="storage"/> is <see langword="null"/>.</exception>
	public PreferencesClientConfigCache(IKeyValueStorage storage)
	{
		ArgumentNullException.ThrowIfNull(storage);
		this.storage = storage;
	}
	#endregion

	#region IClientConfigCache Implementation
	/// <inheritdoc />
	public Task<string?> ReadAsync() => storage.ReadAsync(Key);

	/// <inheritdoc />
	public Task WriteAsync(string json) => storage.WriteAsync(Key, json);
	#endregion
}
