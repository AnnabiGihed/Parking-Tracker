using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tells the stores whether the server holds the driver's data (ADR-0043). It is on when <c>GET /client-config</c> says
///              <c>accountResources: true</c>. The client configuration is no longer kept on the phone, so a phone that starts without a connection
///              would read the default (off) and fall back to the device stores, which the move has emptied. The marker <c>pt.accountMove</c> of the
///              move therefore keeps the switch on: once the move ran, the data lives on the server, whatever the configuration says.
/// </summary>
public sealed class AccountResourcesSwitch
{
	#region Fields
	/// <summary>
	/// The client configuration, which carries the flag.
	/// </summary>
	private readonly IClientConfigProvider configuration;

	/// <summary>
	/// The preferences that hold the marker of the move.
	/// </summary>
	private readonly IKeyValueStorage preferences;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountResourcesSwitch"/> class.
	/// </summary>
	/// <param name="configuration">The client configuration, which carries the flag.</param>
	/// <param name="preferences">The preferences that hold the marker of the move.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AccountResourcesSwitch(IClientConfigProvider configuration, IKeyValueStorage preferences)
	{
		ArgumentNullException.ThrowIfNull(configuration);
		ArgumentNullException.ThrowIfNull(preferences);
		this.configuration = configuration;
		this.preferences = preferences;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether the server holds the driver's data.
	/// </summary>
	/// <returns>A task with <see langword="true"/> when the configuration says so or the move already ran.</returns>
	public async Task<bool> IsOnAsync()
	{
		if (configuration.Current.AccountResources)
		{
			return true;
		}

		var marker = await preferences.ReadAsync(AccountMove.MarkerKey).ConfigureAwait(false);
		return !string.IsNullOrEmpty(marker);
	}
	#endregion
}
