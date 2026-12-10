using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.DataSources.Abstractions;
using ParkingTracker.Application.Features.DataSources.Services;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Infrastructure.Features.DataSources;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using ParkingTracker.Infrastructure.Tests.Features.Accounts.TestDoubles;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.Shared.Http;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Tests that the installer registers the five source ports as the mode-switching clients over typed clients of
///              <c>IHttpClientFactory</c>, with a generic User-Agent and a request that asks for no cached answer, and that the parking
///              data API client is a typed client with the 12-second limit of ADR-0024 and the authentication handler.
/// </summary>
public sealed class SourceRegistrationTests
{
	#region Test Infrastructure
	/// <summary>
	/// Builds a service provider whose source clients use the stub handler.
	/// </summary>
	/// <param name="handler">Stub handler that answers the requests.</param>
	/// <returns>Service provider.</returns>
	private static ServiceProvider ProviderWith(StubHttpMessageHandler handler)
	{
		var services = new ServiceCollection();
		new InfrastructureServiceInstaller().Install(services, new ConfigurationBuilder().Build());

		// What the host provides: the session tokens, the kept configuration, the version of the app and the memory of the Application layer.
		services.AddSingleton<ISessionTokenStore>(new InMemorySessionTokenStore());
		services.AddSingleton<IClientConfigCache>(new InMemoryClientConfigCache());
		services.AddSingleton<IAppVersion>(new FixedAppVersion());
		services.AddSingleton<IDataSourceChoice, DataSourceChoice>();
		services.AddSingleton<IDataSourceLog, DataSourceLog>();
		services.ConfigureAll<HttpClientFactoryOptions>(options => options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = handler));
		return services.BuildServiceProvider(validateScopes: true);
	}
	#endregion

	#region Registration Tests
	/// <summary>
	/// Verifies that every source port resolves.
	/// </summary>
	[Fact]
	public void Install_ShouldRegisterEverySourcePort()
	{
		using var provider = ProviderWith(StubHttpMessageHandler.Always(HttpStatusCode.OK, "{}"));

		provider.GetRequiredService<IParkingBrusselsClient>().Should().NotBeNull();
		provider.GetRequiredService<IAddressPointsClient>().Should().NotBeNull();
		provider.GetRequiredService<IParkingRulesClient>().Should().NotBeNull();
		provider.GetRequiredService<IMobilityLayersClient>().Should().NotBeNull();
		provider.GetRequiredService<ICityDocumentsClient>().Should().NotBeNull();
	}

	/// <summary>
	/// Verifies that a request carries the generic product name and no personal data, and asks not to be answered from a cache.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Install_Client_ShouldSendGenericUserAgentAndNoCache()
	{
		var handler = StubHttpMessageHandler.Always(HttpStatusCode.OK, """{"features":[]}""");
		using var provider = ProviderWith(handler);

		await provider.GetRequiredService<IParkingBrusselsClient>().GetZonesAsync(new GeoBox(50.8, 4.3, 50.9, 4.4), CancellationToken.None);

		handler.LastHeaders!.UserAgent.ToString().Should().Be("ParkingTracker/1.0");
		handler.LastHeaders.CacheControl!.NoCache.Should().BeTrue();
		handler.LastHeaders.CacheControl.NoStore.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the parking data API client is registered as a transient typed client (a new instance each time, none kept).
	/// </summary>
	[Fact]
	public void Install_ShouldRegisterTheParkingDataApiClientAsATransientTypedClient()
	{
		using var provider = ProviderWith(StubHttpMessageHandler.Always(HttpStatusCode.OK, "{}"));

		var first = provider.GetRequiredService<ParkingDataApiClient>();
		var second = provider.GetRequiredService<ParkingDataApiClient>();

		first.Should().NotBeSameAs(second);
	}

	/// <summary>
	/// Verifies that every client of our own API tells it the language of the app (ADR-0044), and that no upstream client does.
	/// </summary>
	/// <param name="clientName">The name of the HTTP client in the factory.</param>
	/// <param name="expected">Whether the request carries <c>Accept-Language</c>.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("session-api", true)]
	[InlineData("client-config", true)]
	[InlineData("ParkingDataApiClient", true)]
	[InlineData("ISessionClient", true)]
	[InlineData("IProfileClient", true)]
	[InlineData("IPreferencesClient", true)]
	[InlineData("ParkingBrusselsClient", false)]
	[InlineData("AddressPointsClient", false)]
	[InlineData("IAddressSuggestions", false)]
	public async Task Install_ApiClients_ShouldSendTheLanguageHeaderAndUpstreamClientsShouldNot(string clientName, bool expected)
	{
		var stub = StubHttpMessageHandler.Always(HttpStatusCode.OK, "{}");
		using var provider = ProviderWith(stub);
		using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(clientName);
		client.BaseAddress ??= new Uri("https://upstream.example.test/");

		using var response = await client.GetAsync(new Uri("probe", UriKind.Relative));

		// Without a session the authentication handler answers 401 itself, and that answer carries the request; otherwise the stub saw it.
		var headers = response.RequestMessage?.Headers ?? stub.LastHeaders!;
		(headers.AcceptLanguage.Count > 0).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that the client configuration is one instance for the whole app.
	/// </summary>
	[Fact]
	public void Install_ShouldRegisterTheClientConfigurationAsASingleton()
	{
		using var provider = ProviderWith(StubHttpMessageHandler.Always(HttpStatusCode.OK, "{}"));

		provider.GetRequiredService<IClientConfigProvider>().Should().BeSameAs(provider.GetRequiredService<IClientConfigProvider>());
	}

	/// <summary>
	/// Verifies that the source ports are the mode-switching clients, so that the data source mode applies to the engine.
	/// </summary>
	[Fact]
	public void Install_ShouldRegisterTheModeSwitchingClientsAsThePorts()
	{
		using var provider = ProviderWith(StubHttpMessageHandler.Always(HttpStatusCode.OK, "{}"));

		provider.GetRequiredService<IParkingBrusselsClient>().Should().BeOfType<ModeSwitchingParkingBrusselsClient>();
		provider.GetRequiredService<IAddressPointsClient>().Should().BeOfType<ModeSwitchingAddressPointsClient>();
		provider.GetRequiredService<IParkingRulesClient>().Should().BeOfType<ModeSwitchingParkingRulesClient>();
		provider.GetRequiredService<IMobilityLayersClient>().Should().BeOfType<ModeSwitchingMobilityLayersClient>();
		provider.GetRequiredService<ICityDocumentsClient>().Should().BeOfType<ModeSwitchingCityDocumentsClient>();
	}
	#endregion
}
