using System.Globalization;

namespace ParkingTracker.Application.Features.ClientConfig.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rules the phone applies to the minimum app version it is told (architecture 5.9). A minimum that is not a version, or
///              whose major version is more than one above the version of the app, is ignored: a mistake of the server must not lock every
///              phone out of the app. The update screen shows only when the app is older than an accepted minimum.
/// </summary>
public static class MinimumVersionRule
{
	#region Constants
	/// <summary>
	/// How many major versions above its own the phone still believes a minimum.
	/// </summary>
	public const int MaximumMajorStep = 1;
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads a minimum version and applies the guards.
	/// </summary>
	/// <param name="text">The minimum as the server wrote it, for example <c>1.2.0</c>.</param>
	/// <param name="appVersion">The version of the running app.</param>
	/// <returns>The version, or <see langword="null"/> when the text is not a version or its major version is more than one above the app's.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="appVersion"/> is <see langword="null"/>.</exception>
	public static Version? TryAccept(string? text, Version appVersion)
	{
		ArgumentNullException.ThrowIfNull(appVersion);
		if (string.IsNullOrWhiteSpace(text) || !Version.TryParse(text.Trim(), out var minimum))
		{
			return null;
		}

		return minimum.Major > appVersion.Major + MaximumMajorStep ? null : minimum;
	}

	/// <summary>
	/// Tells whether the app is older than the minimum version.
	/// </summary>
	/// <param name="appVersion">The version of the running app.</param>
	/// <param name="minimum">The accepted minimum version.</param>
	/// <returns><see langword="true"/> when the app must be updated.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static bool IsUpdateRequired(Version appVersion, Version minimum)
	{
		ArgumentNullException.ThrowIfNull(appVersion);
		ArgumentNullException.ThrowIfNull(minimum);
		return Normalise(appVersion) < Normalise(minimum);
	}

	/// <summary>
	/// Formats a version for a message.
	/// </summary>
	/// <param name="version">The version.</param>
	/// <returns>The version as <c>major.minor.build</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="version"/> is <see langword="null"/>.</exception>
	public static string Format(Version version)
	{
		ArgumentNullException.ThrowIfNull(version);
		var normal = Normalise(version);
		return string.Create(CultureInfo.InvariantCulture, $"{normal.Major}.{normal.Minor}.{normal.Build}");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Fills the parts a version leaves out (<c>1.2</c> has no build, <c>1.2.3</c> no revision) with zero, so that <c>1.2</c> equals <c>1.2.0</c>.
	/// </summary>
	/// <param name="version">The version.</param>
	/// <returns>The version with three parts.</returns>
	private static Version Normalise(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));
	#endregion
}
