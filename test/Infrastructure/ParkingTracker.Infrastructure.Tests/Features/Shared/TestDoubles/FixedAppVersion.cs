using ParkingTracker.Application.Features.ClientConfig.Abstractions;

namespace ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : An app version that a test chooses, 1.2.0 unless it says otherwise.
/// </summary>
public sealed class FixedAppVersion : IAppVersion
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FixedAppVersion"/> class.
	/// </summary>
	/// <param name="current">The version, or <see langword="null"/> for 1.2.0.</param>
	public FixedAppVersion(Version? current = null)
	{
		Current = current ?? new Version(1, 2, 0);
	}
	#endregion

	#region IAppVersion Implementation
	/// <inheritdoc />
	public Version Current { get; }
	#endregion
}
