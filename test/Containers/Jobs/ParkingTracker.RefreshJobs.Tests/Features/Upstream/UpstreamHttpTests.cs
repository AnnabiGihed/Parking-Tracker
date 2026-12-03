using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.RefreshJobs.Features.Upstream;
using ParkingTracker.RefreshJobs.Tests.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Upstream;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the reads of the upstream services (architecture 5.6): the gate lets at most two requests to one host run at
///              once and limits each host separately, the client built by the host registration sends exactly one request (no automatic
///              retry) with its user agent and no-cache headers, and a status is refused when retrying cannot help and unavailable
///              when it can.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class UpstreamHttpTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="UpstreamHttpTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public UpstreamHttpTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Gate Tests
	/// <summary>
	/// Verifies that five requests to one host never run more than two at once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Gate_WithFiveRequestsToOneHost_ShouldRunAtMostTwoAtOnce()
	{
		var gate = new UpstreamHostGate(Options.Create(new RefreshJobsOptions()));
		var inFlight = 0;
		var peak = 0;

		async Task RunOneAsync()
		{
			using var place = await gate.EnterAsync(new Uri("https://one.example/a"), CancellationToken.None).ConfigureAwait(false);
			var now = Interlocked.Increment(ref inFlight);
			var seen = Volatile.Read(ref peak);
			while (now > seen && Interlocked.CompareExchange(ref peak, now, seen) != seen)
			{
				seen = Volatile.Read(ref peak);
			}

			await Task.Delay(TimeSpan.FromMilliseconds(50)).ConfigureAwait(false);
			_ = Interlocked.Decrement(ref inFlight);
		}

		await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RunOneAsync()));

		peak.Should().Be(2);
	}

	/// <summary>
	/// Verifies that a full host does not hold back another host and that a place is free again once released.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Gate_ShouldLimitEachHostSeparately()
	{
		var gate = new UpstreamHostGate(Options.Create(new RefreshJobsOptions()));
		using var first = await gate.EnterAsync(new Uri("https://one.example/a"), CancellationToken.None);
		var second = await gate.EnterAsync(new Uri("https://one.example/b"), CancellationToken.None);
		var waiting = gate.EnterAsync(new Uri("https://one.example/c"), CancellationToken.None);

		using var other = await gate.EnterAsync(new Uri("https://two.example/a"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
		await Task.Delay(TimeSpan.FromMilliseconds(200));
		waiting.IsCompleted.Should().BeFalse();
		second.Dispose();
		using var third = await waiting.WaitAsync(TimeSpan.FromSeconds(5));

		third.Should().NotBeNull();
	}
	#endregion

	#region Client Tests
	/// <summary>
	/// Verifies that the client built by the host registration sends the user agent and the no-cache headers.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task UpstreamClient_ShouldSendTheUserAgentAndNoCache()
	{
		var capture = new CapturingHandler(HttpStatusCode.OK);
		using var provider = BuildClients(capture);

		using var response = await provider.GetRequiredService<IHttpClientFactory>().CreateClient(UpstreamHttpRegistration.UpstreamClientName).GetAsync(new Uri("https://one.example/data"));

		capture.Requests.Should().ContainSingle();
		var request = capture.Requests[0];
		request.UserAgent.Should().Be("ParkingTracker/1.0");
		request.NoCache.Should().BeTrue();
		request.NoStore.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that an answer of 500 gets exactly one request: the standard resilience handler is removed from the client.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task UpstreamClient_On500_ShouldSendExactlyOneRequest()
	{
		var capture = new CapturingHandler(HttpStatusCode.InternalServerError);
		using var provider = BuildClients(capture);

		using var response = await provider.GetRequiredService<IHttpClientFactory>().CreateClient(UpstreamHttpRegistration.UpstreamClientName).GetAsync(new Uri("https://one.example/data"));

		response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
		capture.Requests.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies, through the whole host, that a failing layer is asked for once and not again within the run.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PageReader_On500_ShouldAskTheLayerOnce()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("chargers").Status("chargers", 0, HttpStatusCode.InternalServerError);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		_ = await host.RunRegionAsync();

		upstream.Requested.Count(address => address.Query.Contains("evse", StringComparison.Ordinal)).Should().Be(1);
	}
	#endregion

	#region Status Tests
	/// <summary>
	/// Verifies that a 404 is refused, which retrying cannot fix.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PageReader_On404_ShouldBeRefused()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("chargers").Status("chargers", 0, HttpStatusCode.NotFound);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Mobility.Refused");
	}

	/// <summary>
	/// Verifies that 503, 429 and 408 are unavailable, which a later run can fix.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.RequestTimeout)]
	public async Task PageReader_OnATransientStatus_ShouldBeUnavailable(HttpStatusCode status)
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("chargers").Status("chargers", 0, status);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Mobility.Unavailable");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the clients of the host registration with a handler that captures the requests.
	/// </summary>
	/// <param name="capture">The handler.</param>
	/// <returns>The service provider.</returns>
	private static ServiceProvider BuildClients(CapturingHandler capture)
	{
		var services = new ServiceCollection();
		_ = services.AddUpstreamClients();
		_ = services.AddHttpClient(UpstreamHttpRegistration.UpstreamClientName).ConfigurePrimaryHttpMessageHandler(() => capture);
		return services.BuildServiceProvider();
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A handler that answers every request with a status and keeps what it saw.
	/// </summary>
	private sealed class CapturingHandler : HttpMessageHandler
	{
		#region Fields
		/// <summary>
		/// The status of every answer.
		/// </summary>
		private readonly HttpStatusCode status;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="CapturingHandler"/> class.
		/// </summary>
		/// <param name="status">The status of every answer.</param>
		public CapturingHandler(HttpStatusCode status)
		{
			this.status = status;
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets the requests seen.
		/// </summary>
		public List<SeenRequest> Requests { get; } = [];
		#endregion

		#region HttpMessageHandler Overrides
		/// <inheritdoc />
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Requests.Add(new SeenRequest(request.Headers.UserAgent.ToString(), request.Headers.CacheControl?.NoCache == true, request.Headers.CacheControl?.NoStore == true));
			return Task.FromResult(new HttpResponseMessage(status));
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : What the handler saw of a request.
	/// </summary>
	/// <param name="UserAgent">The user agent.</param>
	/// <param name="NoCache">Whether the request said no-cache.</param>
	/// <param name="NoStore">Whether the request said no-store.</param>
	private sealed record SeenRequest(string UserAgent, bool NoCache, bool NoStore);
	#endregion
}
