namespace ParkingTracker.AdminWeb.Features.ReverseProxy;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of the trust in the shared reverse proxy (ADR-0029), as the API reads them. The key is the secret the
///              proxy adds to every request it forwards; the server mounts it as the secret file <c>ReverseProxy__Key</c>. The admin
///              app also sends it to the API, which keeps the forwarded client address of the request only when the key is right.
/// </summary>
public sealed class ReverseProxyOptions
{
	#region Constants
	/// <summary>
	/// The configuration section of the settings.
	/// </summary>
	public const string SectionName = "ReverseProxy";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the proxy key; empty or <see langword="null"/> when none is configured.
	/// </summary>
	public string? Key { get; set; }
	#endregion
}
