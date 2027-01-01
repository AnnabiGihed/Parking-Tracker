namespace ParkingTracker.Application.Features.Shared.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Port that opens something outside the app: an address, in the application the phone chooses for it (Waze, Google Maps, a
///              store page, a website or the e-mail application), or an installed application by its package name. The screens never
///              open links themselves.
/// </summary>
public interface ILinkLauncher
{
	#region Methods
	/// <summary>
	/// Opens an address in the application the device associates with it.
	/// </summary>
	/// <param name="uri">The address to open, for example an <c>https</c> or <c>mailto</c> address.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns><see langword="true"/> when an application accepted the address; <see langword="false"/> when none could open it.</returns>
	Task<bool> OpenAsync(Uri uri, CancellationToken cancellationToken = default);

	/// <summary>
	/// Opens an installed application on its own start screen. Nothing is handed to the application.
	/// </summary>
	/// <param name="packageName">The package name of the application, for example <c>com.example.app</c>.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns><see langword="true"/> when the application opened; <see langword="false"/> when it is not installed or cannot be opened.</returns>
	/// <exception cref="ArgumentException"><paramref name="packageName"/> is empty or white space.</exception>
	Task<bool> OpenAppAsync(string packageName, CancellationToken cancellationToken = default);
	#endregion
}
