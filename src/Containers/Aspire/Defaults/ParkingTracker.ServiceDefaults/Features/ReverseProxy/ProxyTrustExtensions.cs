using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Pivot.Framework.Containers.AspNetCore.ReverseProxy;

namespace ParkingTracker.ServiceDefaults.Features.ReverseProxy;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers Pivot's trust in the shared reverse proxy (ADR-0029, ADR-0050) with the key header of this deployment. The
///              API and the admin app share it, because both read the header Caddy adds and the admin app sends it to the API.
/// </summary>
public static class ProxyTrustExtensions
{
	#region Constants
	/// <summary>
	/// The header that carries the proxy key; the Caddy block in <c>deploy/parking.Caddyfile</c> sets the same name.
	/// </summary>
	public const string KeyHeaderName = "X-PT-Proxy-Key"; // not-user-text: an HTTP header name
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the proxy settings and their validation at start: Production refuses to start without a key.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration holding the <c>ReverseProxy</c> section.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingProxyTrust(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);

		// Pivot refuses a missing key too, but its message cannot name the configuration key and the secret file of this deployment.
		_ = services.AddOptions<ReverseProxyTrustOptions>().Validate<IHostEnvironment>(
			static (options, environment) => !environment.IsProduction() || !string.IsNullOrWhiteSpace(options.Key),
			$"The proxy key '{ReverseProxyTrustOptions.SectionName}:Key' is not configured: mount it as the file ReverseProxy__Key in the secrets folder."); // not-user-text: a configuration error for the operator, written to the log
		return services.AddPivotReverseProxyTrust(
			configuration.GetSection(ReverseProxyTrustOptions.SectionName),
			static options => options.KeyHeaderName = KeyHeaderName);
	}
	#endregion
}
