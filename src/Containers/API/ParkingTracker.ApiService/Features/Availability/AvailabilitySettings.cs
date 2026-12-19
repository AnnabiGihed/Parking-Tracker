using Microsoft.Extensions.Options;
using ParkingTracker.ApiService.Features.ClientConfig;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;

namespace ParkingTracker.ApiService.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Gives the use cases of spot availability their <see cref="IAvailabilitySettings"/> in the API host. The kill switch is the one of
///              <see cref="AvailabilityOptions"/>; the minimum app version is the one <c>GET /client-config</c> serves today, dated change
///              included, so an event counts for exactly the app versions the phone is allowed to run and the two never disagree.
/// </summary>
public sealed class AvailabilitySettings : IAvailabilitySettings
{
	#region Fields
	/// <summary>
	/// The availability settings, for the kill switch.
	/// </summary>
	private readonly AvailabilityOptions availability;

	/// <summary>
	/// The client settings, which hold the minimum app version and its dated change.
	/// </summary>
	private readonly ClientConfigOptions clientConfig;

	/// <summary>
	/// The clock that decides whether a dated minimum applies.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilitySettings"/> class.
	/// </summary>
	/// <param name="availability">The availability settings.</param>
	/// <param name="clientConfig">The client settings.</param>
	/// <param name="clock">The clock that decides whether a dated minimum applies.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AvailabilitySettings(IOptions<AvailabilityOptions> availability, IOptions<ClientConfigOptions> clientConfig, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(availability);
		ArgumentNullException.ThrowIfNull(clientConfig);
		ArgumentNullException.ThrowIfNull(clock);
		this.availability = availability.Value;
		this.clientConfig = clientConfig.Value;
		this.clock = clock;
	}
	#endregion

	#region IAvailabilitySettings Implementation
	/// <inheritdoc />
	public bool Enabled => availability.Enabled;

	/// <inheritdoc />
	public Version MinimumAppVersion => Version.TryParse(clientConfig.MinimumAppVersionAt(clock.GetUtcNow()), out var version) ? version : new Version(int.MaxValue, 0, 0);
	#endregion
}
