using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Backend.Application.Features.Administration.Abstractions;
using ParkingTracker.RefreshJobs.Features.DeadMan;
using ParkingTracker.RefreshJobs.Features.Upstream;
using ParkingTracker.RefreshJobs.Tests.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.DeadMan;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the dead-man ping of the refresh jobs (architecture 5.6, runbook): the ping goes out only for an https address,
///              a missing, empty or non-https value sends nothing, a failed ping is logged without the address and never throws, the
///              addresses are read from the secret files when the configuration has none, and through the whole host a succeeded run
///              pings once while a failed run does not.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class DeadManPingerTests
{
	#region Constants
	/// <summary>
	/// The address that must never appear in a log.
	/// </summary>
	private const string RegionAddress = "https://hc.example/ping/region-secret";

	/// <summary>
	/// The address of the roadworks check.
	/// </summary>
	private const string RoadworksAddress = "https://hc.example/ping/roadworks-secret";

	/// <summary>
	/// The address of the check of the City of Brussels.
	/// </summary>
	private const string BruxellesAddress = "https://hc.example/ping/bruxelles-secret";

	/// <summary>
	/// The address of the check of the City documents.
	/// </summary>
	private const string CityDocumentsAddress = "https://hc.example/ping/city-documents-secret";

	/// <summary>
	/// The address of the shared check of the municipalities.
	/// </summary>
	private const string MunicipalitiesAddress = "https://hc.example/ping/municipalities-secret";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DeadManPingerTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public DeadManPingerTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Pinger Tests
	/// <summary>
	/// Verifies that the region key pings the region address once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Ping_WithAnHttpsAddress_ShouldSendOneRequestToIt()
	{
		var handler = new PingHandler(HttpStatusCode.OK);

		await PingerOf(handler, new DeadManOptions { Region = RegionAddress, Roadworks = RoadworksAddress }, new CollectingLogger()).PingAsync("Region", CancellationToken.None);

		handler.Addresses.Should().Equal(new Uri(RegionAddress));
	}

	/// <summary>
	/// Verifies that the roadworks key pings the roadworks address.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Ping_WithTheRoadworksKey_ShouldSendOneRequestToTheRoadworksAddress()
	{
		var handler = new PingHandler(HttpStatusCode.OK);

		await PingerOf(handler, new DeadManOptions { Region = RegionAddress, Roadworks = RoadworksAddress }, new CollectingLogger()).PingAsync("Roadworks", CancellationToken.None);

		handler.Addresses.Should().Equal(new Uri(RoadworksAddress));
	}

	/// <summary>
	/// Verifies that the key of the City of Brussels pings its own address, and that a key without a check pings nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Ping_WithTheBruxellesKey_ShouldSendOneRequestToItsAddressAndAnUnknownKeyNothing()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		var pinger = PingerOf(handler, new DeadManOptions { Region = RegionAddress, Roadworks = RoadworksAddress, Bruxelles = BruxellesAddress }, new CollectingLogger());

		await pinger.PingAsync("bruxelles", CancellationToken.None);
		await pinger.PingAsync("ixelles", CancellationToken.None);

		handler.Addresses.Should().Equal(new Uri(BruxellesAddress));
	}

	/// <summary>
	/// Verifies that the key of the City documents check pings its own address only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Ping_WithTheCityDocumentsKey_ShouldSendOneRequestToItsAddress()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		var pinger = PingerOf(handler, new DeadManOptions { Region = RegionAddress, Bruxelles = BruxellesAddress, CityDocuments = CityDocumentsAddress, Shadow = "https://hc.example/ping/shadow-secret" }, new CollectingLogger());

		await pinger.PingAsync("CityDocuments", CancellationToken.None);
		await pinger.PingAsync("Shadow", CancellationToken.None);

		handler.Addresses.Should().Equal(new Uri(CityDocumentsAddress));
	}

	/// <summary>
	/// Verifies that a missing, empty, blank or non-https address sends nothing.
	/// </summary>
	/// <param name="address">The configured address.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("http://hc.example/ping/plain")]
	[InlineData("not an address")]
	public async Task Ping_WithoutAnHttpsAddress_ShouldSendNothing(string? address)
	{
		var handler = new PingHandler(HttpStatusCode.OK);

		await PingerOf(handler, new DeadManOptions { Region = address }, new CollectingLogger()).PingAsync("Region", CancellationToken.None);

		handler.Addresses.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failed ping is logged without the address and does not throw.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Ping_WhenTheRequestFails_ShouldLogWithoutTheAddressAndNotThrow()
	{
		var logger = new CollectingLogger();
		var handler = new PingHandler(new HttpRequestException("unreachable " + RegionAddress));

		var act = async () => await PingerOf(handler, new DeadManOptions { Region = RegionAddress }, logger).PingAsync("Region", CancellationToken.None).ConfigureAwait(false);

		await act.Should().NotThrowAsync();
		logger.Messages.Should().ContainSingle();
		logger.Messages[0].Should().NotContain("region-secret");
	}

	/// <summary>
	/// Verifies that a status that is not a success is logged without the address and does not throw.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Ping_WhenTheAnswerIsNotASuccess_ShouldLogWithoutTheAddress()
	{
		var logger = new CollectingLogger();

		await PingerOf(new PingHandler(HttpStatusCode.InternalServerError), new DeadManOptions { Region = RegionAddress }, logger).PingAsync("Region", CancellationToken.None);

		logger.Messages.Should().ContainSingle();
		logger.Messages[0].Should().Contain("500").And.NotContain("region-secret");
	}

	/// <summary>
	/// Verifies that no log line of any category, at any level, holds the address of the check, whether the ping succeeds, is refused or throws. The
	/// logging of the HTTP client is removed from the dead-man client because it prints the address.
	/// </summary>
	/// <param name="failure">How the ping ends: an answer of 200, an answer of 500, or an exception.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("ok")]
	[InlineData("500")]
	[InlineData("throws")]
	public async Task Ping_ShouldNeverWriteTheAddressToAnyLog(string failure)
	{
		var sink = new CollectingLogger();
		var handler = failure switch
		{
			"ok" => new PingHandler(HttpStatusCode.OK),
			"500" => new PingHandler(HttpStatusCode.InternalServerError),
			_ => new PingHandler(new HttpRequestException("unreachable " + RegionAddress)),
		};
		var services = new ServiceCollection();
		_ = services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(new SinkProvider(sink)));
		_ = services.AddUpstreamClients();
		_ = services.AddHttpClient(UpstreamHttpRegistration.DeadManClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
		await using var provider = services.BuildServiceProvider();
		var pinger = new DeadManPinger(provider.GetRequiredService<IHttpClientFactory>(), Options.Create(new DeadManOptions { Region = RegionAddress }), provider.GetRequiredService<ILogger<DeadManPinger>>());

		await pinger.PingAsync("Region", CancellationToken.None);

		handler.Addresses.Should().ContainSingle();
		sink.Messages.Should().NotContain(message => message.Contains("region-secret", StringComparison.Ordinal) || message.Contains("hc.example", StringComparison.Ordinal));
	}
	#endregion

	#region Options Tests
	/// <summary>
	/// Verifies that the addresses are read from the three secret files and trimmed.
	/// </summary>
	[Fact]
	public void ReadMissingFrom_WithBothFiles_ShouldReadAndTrimThem()
	{
		var directory = NewDirectory();
		File.WriteAllText(Path.Combine(directory, DeadManOptions.RegionFile), RegionAddress + "\n");
		File.WriteAllText(Path.Combine(directory, DeadManOptions.RoadworksFile), "  " + RoadworksAddress + "  ");
		File.WriteAllText(Path.Combine(directory, DeadManOptions.BruxellesFile), BruxellesAddress);
		var options = new DeadManOptions();

		options.ReadMissingFrom(directory);

		options.Region.Should().Be(RegionAddress);
		options.Roadworks.Should().Be(RoadworksAddress);
		options.Bruxelles.Should().Be(BruxellesAddress);
	}

	/// <summary>
	/// Verifies that the City documents and the shadow addresses are read from their secret files and trimmed.
	/// </summary>
	[Fact]
	public void ReadMissingFrom_WithTheCityDocumentsAndShadowFiles_ShouldReadAndTrimThem()
	{
		var directory = NewDirectory();
		File.WriteAllText(Path.Combine(directory, DeadManOptions.CityDocumentsFile), CityDocumentsAddress + "\n");
		File.WriteAllText(Path.Combine(directory, DeadManOptions.ShadowFile), "  https://hc.example/ping/shadow-secret ");
		var options = new DeadManOptions();

		options.ReadMissingFrom(directory);

		DeadManOptions.CityDocumentsFile.Should().Be("deadman_check_city_documents_url");
		DeadManOptions.ShadowFile.Should().Be("deadman_shadow_url");
		options.CityDocuments.Should().Be(CityDocumentsAddress);
		options.Shadow.Should().Be("https://hc.example/ping/shadow-secret");
	}

	/// <summary>
	/// Verifies that the address of the shared municipalities check is read from its secret file and trimmed.
	/// </summary>
	[Fact]
	public void ReadMissingFrom_WithTheMunicipalitiesFile_ShouldReadAndTrimIt()
	{
		var directory = NewDirectory();
		File.WriteAllText(Path.Combine(directory, DeadManOptions.MunicipalitiesFile), " https://hc.example/ping/municipalities-secret" + "\n");
		var options = new DeadManOptions();

		options.ReadMissingFrom(directory);

		DeadManOptions.MunicipalitiesFile.Should().Be("deadman_refresh_municipalities_url");
		options.Municipalities.Should().Be("https://hc.example/ping/municipalities-secret");
	}

	/// <summary>
	/// Verifies that a missing or empty file leaves no address, so nothing is pinged.
	/// </summary>
	[Fact]
	public void ReadMissingFrom_WithAMissingAndAnEmptyFile_ShouldLeaveNoAddress()
	{
		var directory = NewDirectory();
		File.WriteAllText(Path.Combine(directory, DeadManOptions.RoadworksFile), string.Empty);
		var options = new DeadManOptions();

		options.ReadMissingFrom(directory);

		options.Region.Should().BeNull();
		options.Roadworks.Should().BeEmpty();
		Uri.TryCreate(options.Roadworks, UriKind.Absolute, out _).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an address that is already configured is not replaced by the file.
	/// </summary>
	[Fact]
	public void ReadMissingFrom_WithAConfiguredAddress_ShouldKeepIt()
	{
		var directory = NewDirectory();
		File.WriteAllText(Path.Combine(directory, DeadManOptions.RegionFile), "https://hc.example/other");
		var options = new DeadManOptions { Region = RegionAddress };

		options.ReadMissingFrom(directory);

		options.Region.Should().Be(RegionAddress);
	}
	#endregion

	#region Pipeline Tests
	/// <summary>
	/// Verifies that a succeeded run pings the region address once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheRunSucceeds_ShouldPingOnce()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion(), 50, services => Configure(services, handler));

		var result = await host.RunRegionAsync();

		result.IsSuccess.Should().BeTrue();
		handler.Addresses.Should().Equal(new Uri(RegionAddress));
	}

	/// <summary>
	/// Verifies that a failed run does not ping.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheRunFails_ShouldNotPing()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("chargers").Status("chargers", 0, HttpStatusCode.InternalServerError);
		await using var host = await PipelineHost.StartAsync(server, upstream, 50, services => Configure(services, handler));

		_ = await host.RunRegionAsync();

		handler.Addresses.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failing ping leaves a succeeded run succeeded.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenThePingFails_ShouldStillSucceed()
	{
		var handler = new PingHandler(new HttpRequestException("unreachable"));
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion(), 50, services => Configure(services, handler));

		var result = await host.RunRegionAsync();

		result.Value.Status.Should().Be(ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs.RunStatus.Succeeded);
	}

	/// <summary>
	/// Verifies that a succeeded run of the City of Brussels pings its own address once, not the region one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheBruxellesRunSucceeds_ShouldPingItsOwnAddress()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion().WithBruxelles(), 50, services => Configure(services, handler));

		var result = await host.RunBruxellesAsync();

		result.IsSuccess.Should().BeTrue();
		handler.Addresses.Should().Equal(new Uri(BruxellesAddress));
	}

	/// <summary>
	/// Verifies that the key of the shared municipalities check pings its own address only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Ping_WithTheMunicipalitiesKey_ShouldSendOneRequestToItsAddress()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		var pinger = PingerOf(handler, new DeadManOptions { Bruxelles = BruxellesAddress, Municipalities = MunicipalitiesAddress }, new CollectingLogger());

		await pinger.PingAsync("Municipalities", CancellationToken.None);

		handler.Addresses.Should().Equal(new Uri(MunicipalitiesAddress));
	}

	/// <summary>
	/// Verifies that a municipal run that leaves the set of the daily runs incomplete does not ping the shared check.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenOtherMunicipalitiesHaveNotSucceeded_ShouldNotPingTheMunicipalitiesCheck()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion().WithBruxelles(), 50, services => Configure(services, handler));

		_ = await host.RunBruxellesAsync();

		handler.Addresses.Should().NotContain(new Uri(MunicipalitiesAddress));
	}

	/// <summary>
	/// Verifies that the municipal run that completes the set pings the shared check after its own one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheRunCompletesTheMunicipalSet_ShouldPingTheMunicipalitiesCheck()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion().WithBruxelles(), 50, services => Configure(services, handler));
		await host.Harness.ExecuteAsync("UPDATE coverage_areas SET \"Schedules\" = jsonb_set(\"Schedules\", '{Daily,Enabled}', 'false') WHERE \"Code\" NOT IN ('region', 'bruxelles')");

		var result = await host.RunBruxellesAsync();

		result.IsSuccess.Should().BeTrue();
		handler.Addresses.Should().Equal(new Uri(BruxellesAddress), new Uri(MunicipalitiesAddress));
	}

	/// <summary>
	/// Verifies that a failure of the check of the municipal set leaves the run succeeded and its own ping sent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheCheckOfTheMunicipalSetFails_ShouldKeepTheRunAndItsOwnPing()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		var reader = Substitute.For<IAdminReader>();
		_ = reader.AreAllMunicipalDailyRunsSucceededAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("reader down"));
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion().WithBruxelles(), 50, services =>
		{
			Configure(services, handler);
			_ = services.RemoveAll<IAdminReader>().AddScoped(_ => reader);
		});

		var result = await host.RunBruxellesAsync();

		result.IsSuccess.Should().BeTrue();
		handler.Addresses.Should().Equal(new Uri(BruxellesAddress));
	}

	/// <summary>
	/// Verifies that a failed municipal run pings neither check, even when every other municipality succeeded.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheLastMunicipalRunFails_ShouldPingNothing()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		var upstream = new RecordedUpstreamHandler().WithBruxelles().Forget("spaces").Status("spaces", 0, HttpStatusCode.InternalServerError);
		await using var host = await PipelineHost.StartAsync(server, upstream, 50, services => Configure(services, handler));
		await host.Harness.ExecuteAsync("UPDATE coverage_areas SET \"Schedules\" = jsonb_set(\"Schedules\", '{Daily,Enabled}', 'false') WHERE \"Code\" NOT IN ('region', 'bruxelles')");

		_ = await host.RunBruxellesAsync();

		handler.Addresses.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a succeeded City documents check pings its own address once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheCityDocumentsCheckSucceeds_ShouldPingItsOwnAddress()
	{
		var handler = new PingHandler(HttpStatusCode.OK);
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithDocuments(), 50, services => Configure(services, handler));

		var result = await host.RunCityDocumentsAsync();

		result.IsSuccess.Should().BeTrue();
		handler.Addresses.Should().Equal(new Uri(CityDocumentsAddress));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sets the addresses and the handler of the dead-man client of a host.
	/// </summary>
	/// <param name="services">The services of the host.</param>
	/// <param name="handler">The handler that stands in for the check service.</param>
	private static void Configure(IServiceCollection services, PingHandler handler)
	{
		_ = services.PostConfigure<DeadManOptions>(options =>
		{
			options.Region = RegionAddress;
			options.Roadworks = RoadworksAddress;
			options.Bruxelles = BruxellesAddress;
			options.CityDocuments = CityDocumentsAddress;
			options.Municipalities = MunicipalitiesAddress;
		});
		_ = services.AddHttpClient(UpstreamHttpRegistration.DeadManClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
	}

	/// <summary>
	/// Builds a pinger over a handler.
	/// </summary>
	/// <param name="handler">The handler that stands in for the check service.</param>
	/// <param name="options">The addresses.</param>
	/// <param name="logger">The logger.</param>
	/// <returns>The pinger.</returns>
	private static DeadManPinger PingerOf(PingHandler handler, DeadManOptions options, CollectingLogger logger)
	{
		var services = new ServiceCollection();
		_ = services.AddUpstreamClients();
		_ = services.AddHttpClient(UpstreamHttpRegistration.DeadManClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
		var factory = services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
		return new DeadManPinger(factory, Options.Create(options), logger);
	}

	/// <summary>
	/// Creates an empty directory for the secret files.
	/// </summary>
	/// <returns>The path of the directory.</returns>
	private static string NewDirectory()
	{
		var path = Path.Combine(Path.GetTempPath(), "deadman-" + Guid.NewGuid().ToString("N"));
		_ = Directory.CreateDirectory(path);
		return path;
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A handler that stands in for the check service: it answers with a status or throws, and keeps the addresses it was asked for.
	/// </summary>
	private sealed class PingHandler : HttpMessageHandler
	{
		#region Fields
		/// <summary>
		/// The status of every answer, when no exception is set.
		/// </summary>
		private readonly HttpStatusCode status;

		/// <summary>
		/// The exception to throw instead of answering, if any.
		/// </summary>
		private readonly Exception? failure;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="PingHandler"/> class that answers with a status.
		/// </summary>
		/// <param name="status">The status of every answer.</param>
		public PingHandler(HttpStatusCode status)
		{
			this.status = status;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="PingHandler"/> class that throws.
		/// </summary>
		/// <param name="failure">The exception to throw.</param>
		public PingHandler(Exception failure)
		{
			this.failure = failure;
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets the addresses asked for.
		/// </summary>
		public List<Uri> Addresses { get; } = [];
		#endregion

		#region HttpMessageHandler Overrides
		/// <inheritdoc />
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			lock (Addresses)
			{
				Addresses.Add(request.RequestUri!);
			}

			return failure is null ? Task.FromResult(new HttpResponseMessage(status)) : Task.FromException<HttpResponseMessage>(failure);
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A logger that keeps the formatted messages.
	/// </summary>
	private sealed class CollectingLogger : ILogger<DeadManPinger>
	{
		#region Properties
		/// <summary>
		/// Gets the messages logged.
		/// </summary>
		public List<string> Messages { get; } = [];
		#endregion

		#region ILogger Implementation
		/// <inheritdoc />
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		/// <inheritdoc />
		public bool IsEnabled(LogLevel logLevel) => true;

		/// <inheritdoc />
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);
			Messages.Add(formatter(state, exception) + (exception is null ? string.Empty : " " + exception.Message));
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A logger provider that sends every category to one collecting logger, so a test can read all the log lines of a service provider.
	/// </summary>
	private sealed class SinkProvider : ILoggerProvider
	{
		#region Fields
		/// <summary>
		/// The logger every category gets.
		/// </summary>
		private readonly CollectingLogger sink;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="SinkProvider"/> class.
		/// </summary>
		/// <param name="sink">The logger every category gets.</param>
		public SinkProvider(CollectingLogger sink)
		{
			this.sink = sink;
		}
		#endregion

		#region ILoggerProvider Implementation
		/// <inheritdoc />
		public ILogger CreateLogger(string categoryName) => sink;

		/// <inheritdoc />
		public void Dispose()
		{
		}
		#endregion
	}
	#endregion
}
