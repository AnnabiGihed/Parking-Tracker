using Microsoft.Extensions.Options;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;

namespace ParkingTracker.ApiService.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Gives the use cases of the occupied spaces their switch from <see cref="OccupiedSpacesOptions"/>.
/// </summary>
public sealed class OccupiedSpaceSettings : IOccupiedSpaceSettings
{
	#region Fields
	/// <summary>
	/// The settings.
	/// </summary>
	private readonly OccupiedSpacesOptions options;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpaceSettings"/> class.
	/// </summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	public OccupiedSpaceSettings(IOptions<OccupiedSpacesOptions> options)
	{
		ArgumentNullException.ThrowIfNull(options);
		this.options = options.Value;
	}
	#endregion

	#region IOccupiedSpaceSettings Implementation
	/// <inheritdoc />
	public bool Enabled => options.Enabled;
	#endregion
}
