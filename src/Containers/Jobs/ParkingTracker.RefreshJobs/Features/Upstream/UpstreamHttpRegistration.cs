using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

namespace ParkingTracker.RefreshJobs.Features.Upstream;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the HTTP clients of the jobs host with the rules of the upstream sources (architecture 5.6): one attempt
///              per request and no retry inside a run, so the standard resilience handler the service defaults add to every client is
///              removed; an infinite client timeout, because each call carries its own limit of 12 seconds; the user agent and the no-cache
///              header of the phone clients. The dead-man client is plain too, with a short timeout of its own.
/// </summary>
public static class UpstreamHttpRegistration
{
	#region Constants
	/// <summary>
	/// The name of the client that reads the upstream services.
	/// </summary>
	public const string UpstreamClientName = "upstream";

	/// <summary>
	/// The name of the client that sends the dead-man pings.
	/// </summary>
	public const string DeadManClientName = "deadman";

	/// <summary>
	/// The user agent the app sends to every source.
	/// </summary>
	private const string UserAgent = "ParkingTracker/1.0";

	/// <summary>
	/// The seconds a dead-man ping may take.
	/// </summary>
	private const int DeadManTimeoutSeconds = 10;
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the upstream client, the dead-man client and the limits of time of the sources.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddUpstreamClients(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		services.TryAddSingleton(SourceTimeouts.Default);

		// The removal of the standard handler is marked experimental by its package; the rule "one attempt per request" needs it.
#pragma warning disable EXTEXP0001
		_ = services.AddHttpClient(UpstreamClientName, client =>
		{
			client.Timeout = Timeout.InfiniteTimeSpan;
			client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
			client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
		}).RemoveAllResilienceHandlers();
		_ = services.AddHttpClient(DeadManClientName, client => client.Timeout = TimeSpan.FromSeconds(DeadManTimeoutSeconds)).RemoveAllResilienceHandlers().RemoveAllLoggers();
#pragma warning restore EXTEXP0001
		return services;
	}
	#endregion
}
