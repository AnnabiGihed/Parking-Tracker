using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;

namespace ParkingTracker.Application.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IAvailabilityEligibility"/> over the client configuration, the consent, the saved alerts switch and the
///              session. The cheap local switches come first (alerts, session), then the consent, so a driver who does not share causes no
///              load of the configuration.
///              A run that no screen started, such as the detection service, holds only the built-in configuration, which says "off": the
///              configuration is loaded when none is loaded or the loaded one did not offer sharing, within a time limit, and a failure
///              means "not eligible".
/// </summary>
public sealed class AvailabilityEligibility : IAvailabilityEligibility
{
	#region Fields
	/// <summary>
	/// The client configuration, which says whether the server runs availability.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// The consent of the account.
	/// </summary>
	private readonly IAvailabilityConsent consent;

	/// <summary>
	/// The saved settings, which hold the alerts switch.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// The session, which says whether the driver is signed in.
	/// </summary>
	private readonly ISessionClient session;

	/// <summary>
	/// The clock of the time limit of the configuration load.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityEligibility"/> class.
	/// </summary>
	/// <param name="config">The client configuration, which says whether the server runs availability.</param>
	/// <param name="consent">The consent of the account.</param>
	/// <param name="settings">The saved settings, which hold the alerts switch.</param>
	/// <param name="session">The session, which says whether the driver is signed in.</param>
	/// <param name="clock">The clock of the time limit of the configuration load.</param>
	public AvailabilityEligibility(IClientConfigProvider config, IAvailabilityConsent consent, ISettingsStore settings, ISessionClient session, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(consent);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(clock);
		this.config = config;
		this.consent = consent;
		this.settings = settings;
		this.session = session;
		this.clock = clock;
	}
	#endregion

	#region IAvailabilityEligibility Implementation
	/// <inheritdoc />
	public async Task<bool> IsAllowedAsync(CancellationToken cancellationToken = default)
	{
		if (!await settings.GetAlertsEnabledAsync().ConfigureAwait(false) || !await session.IsSignedInAsync(cancellationToken).ConfigureAwait(false))
		{
			return false;
		}

		// The consent comes first, so that a driver who does not share never causes a load of the configuration.
		return await consent.IsOnAsync(cancellationToken).ConfigureAwait(false)
			&& await ServerOffersAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a loaded configuration says that the server offers sharing.
	/// </summary>
	/// <returns><see langword="true"/> when the configuration is loaded and offers it.</returns>
	private bool IsOffered() => config.IsLoaded && config.Current.Availability;

	/// <summary>
	/// Tells whether the client configuration says that the server runs availability, loading the configuration first when no screen did.
	/// </summary>
	/// <param name="cancellationToken">Cancels the check.</param>
	/// <returns>A task with <see langword="true"/> when the server offers the feature; <see langword="false"/> when it does not, or when the
	/// configuration could not be loaded in time.</returns>
	private async Task<bool> ServerOffersAsync(CancellationToken cancellationToken)
	{
		if (IsOffered())
		{
			return true;
		}

		// A service that runs for days may have loaded the configuration before the server switched sharing on.
		await LoadConfigurationAsync(cancellationToken).ConfigureAwait(false);
		return IsOffered();
	}

	/// <summary>
	/// Asks the provider for the configuration within <see cref="AvailabilityRules.ConfigurationLoadLimit"/>; a failure or a time-out leaves it unloaded.
	/// </summary>
	/// <param name="cancellationToken">Cancels the load.</param>
	/// <returns>A task that completes when the load ended.</returns>
	private async Task LoadConfigurationAsync(CancellationToken cancellationToken)
	{
		using var limit = new CancellationTokenSource(AvailabilityRules.ConfigurationLoadLimit, clock);
		using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
		try
		{
			await config.RefreshAsync(either.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The time limit ran out: the configuration stays unloaded and the event is not sent.
		}
#pragma warning disable CA1031 // The provider keeps failures to itself; anything else is also "could not load".
		catch (Exception)
#pragma warning restore CA1031
		{
			// Unloaded configuration means not eligible.
		}
	}
	#endregion
}
