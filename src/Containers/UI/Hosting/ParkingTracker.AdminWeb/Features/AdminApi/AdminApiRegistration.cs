using Microsoft.Extensions.Options;
using ParkingTracker.ServiceDefaults.Features.ReverseProxy;
using Pivot.Framework.Containers.AspNetCore.ReverseProxy;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the three typed clients of the API (the session endpoints and the admin endpoints) with the base address of
///              the API and the proxy key as a default header, so the API honours the visitor address forwarded with each call
///              (ADR-0029). The standard retry handler that the service defaults add to every client is removed from both: a refresh
///              token is single use and the admin calls change data, so nothing here may be sent twice by a handler. A connection is
///              not kept longer than two minutes, so a restarted API is found again at its new address.
/// </summary>
public static class AdminApiRegistration
{
	#region Static Instances
	/// <summary>
	/// The longest time a request of the admin app may take.
	/// </summary>
	private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

	/// <summary>
	/// The longest time a pooled connection to the API is kept.
	/// </summary>
	private static readonly TimeSpan ConnectionLifetime = TimeSpan.FromMinutes(2);
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the settings of the API address and the two typed clients.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration with the <c>AdminApi</c> section.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddAdminApi(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);
		_ = services.AddOptions<AdminApiOptions>().Bind(configuration.GetSection(AdminApiOptions.SectionName)).ValidateOnStart();
		_ = services.AddSingleton<IValidateOptions<AdminApiOptions>, AdminApiOptionsValidator>();

		// RemoveAllResilienceHandlers is marked experimental (EXTEXP0001) in Microsoft.Extensions.Http.Resilience 10.11. It is the only way
		// to take the retry handler of the service defaults off two clients; the call is checked by the host tests (a refresh is sent once).
		// Rule EXTEXP0001, author Gihed Annabi, 12-2026; remove when the package makes the call stable.
#pragma warning disable EXTEXP0001
		_ = services.AddHttpClient<ISessionApi, SessionApiClient>(Configure).ConfigurePrimaryHttpMessageHandler(CreateHandler).RemoveAllResilienceHandlers();
		_ = services.AddHttpClient<IPreferencesApi, PreferencesApiClient>(Configure).ConfigurePrimaryHttpMessageHandler(CreateHandler).RemoveAllResilienceHandlers();
		_ = services.AddHttpClient<IAdminApiClient, AdminApiClient>(Configure).ConfigurePrimaryHttpMessageHandler(CreateHandler).RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
		return services;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sets the base address, the timeout and the proxy key of a client.
	/// </summary>
	/// <param name="provider">The service provider.</param>
	/// <param name="client">The client.</param>
	private static void Configure(IServiceProvider provider, HttpClient client)
	{
		var address = provider.GetRequiredService<IOptions<AdminApiOptions>>().Value.BaseAddress;
		if (Uri.TryCreate(address, UriKind.Absolute, out var parsed))
		{
			client.BaseAddress = parsed;
		}

		client.Timeout = RequestTimeout;
		var key = provider.GetRequiredService<IOptions<ReverseProxyTrustOptions>>().Value.Key;
		if (!string.IsNullOrEmpty(key))
		{
			client.DefaultRequestHeaders.TryAddWithoutValidation(ProxyTrustExtensions.KeyHeaderName, key);
		}
	}

	/// <summary>
	/// Creates the primary handler with a bounded connection lifetime.
	/// </summary>
	/// <returns>The handler.</returns>
	private static SocketsHttpHandler CreateHandler() => new() { PooledConnectionLifetime = ConnectionLifetime };
	#endregion
}
