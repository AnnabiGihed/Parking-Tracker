using Microsoft.Extensions.Options;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;

namespace ParkingTracker.ApiService.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The setting of the shared car, from <see cref="CarSharingOptions"/>.
/// </summary>
public sealed class CarSharingSettings : ICarSharingSettings
{
	#region Fields
	/// <summary>
	/// The options.
	/// </summary>
	private readonly CarSharingOptions options;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarSharingSettings"/> class.
	/// </summary>
	/// <param name="options">The options.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	public CarSharingSettings(IOptions<CarSharingOptions> options)
	{
		ArgumentNullException.ThrowIfNull(options);
		this.options = options.Value;
	}
	#endregion

	#region ICarSharingSettings Implementation
	/// <inheritdoc />
	public bool Enabled => options.Enabled;
	#endregion
}
