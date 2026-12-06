using Microsoft.Extensions.Options;

namespace ParkingTracker.ApiService.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the settings of the client configuration endpoint and checks them when the host starts, so a wrong mode or a
///              minimum version above the latest one keeps the API from starting instead of locking phones out.
/// </summary>
public static class ClientConfigExtensions
{
	#region Public Methods
	/// <summary>
	/// Registers the client configuration settings.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration with the ClientConfig section.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingClientConfig(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);
		_ = services.AddOptions<ClientConfigOptions>().Bind(configuration.GetSection(ClientConfigOptions.SectionName)).ValidateOnStart();
		_ = services.AddSingleton<IValidateOptions<ClientConfigOptions>, ClientConfigOptionsValidator>();
		return services;
	}
	#endregion
}
