using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ParkingTracker.Backend.Application.Features.CityDocuments.Abstractions;
using ParkingTracker.Backend.Application.Features.CityDocuments.Models;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;
using ParkingTracker.RefreshJobs.Tests.Features.CitySectors;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The City documents runs with a delivery of the admin's phone (ADR-0053): a complete valid delivery replaces the City's
///              website and is deleted after the documents check, a partial or expired one is not used, and a failed rebuild keeps it.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CityDeliveryPipelineTests
{
	#region Constants
	/// <summary>
	/// Counts the delivered documents.
	/// </summary>
	private const string DeliveredCount = "SELECT count(*) FROM city_document_uploads";

	/// <summary>
	/// The log event of a step after a run that failed.
	/// </summary>
	private const int DeliveryNotContinuedEvent = 7007;

	/// <summary>
	/// The largest street list.
	/// </summary>
	private const string PentagoneFile = "PENTAGONE.pdf";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDeliveryPipelineTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CityDeliveryPipelineTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that a complete delivery rebuilds the sectors without a request to the City, then runs the documents check and is deleted.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithACompleteDelivery_ShouldUseItThenCheckTheDocumentsAndDeleteIt()
	{
		var upstream = new RecordedUpstreamHandler();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		await DeliverAsync(host, TodaysCityDocuments.Urls, TimeSpan.Zero);

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded);
		var deleted = await JobsHostHarness.WaitUntilAsync(async () => await host.CountAsync(DeliveredCount).ConfigureAwait(false) == 0, TimeSpan.FromSeconds(60));
		deleted.Should().BeTrue("the documents check follows the rebuild and deletes the delivery");
		(await host.CountAsync("SELECT count(*) FROM official_documents")).Should().Be(TodaysCityDocuments.Urls.Count);
		upstream.Requested.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a delivery that lacks a document is not used at all and is kept.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithAPartialDelivery_ShouldReadEveryDocumentFromTheCity()
	{
		var upstream = new RecordedUpstreamHandler().WithRecordedCityPdfs();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		await DeliverAsync(host, TodaysCityDocuments.StreetListUrls, TimeSpan.Zero);

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded);
		upstream.Requested.Should().HaveCount(TodaysCityDocuments.StreetListUrls.Count);
		(await host.CountAsync(DeliveredCount)).Should().Be(TodaysCityDocuments.StreetListUrls.Count);
	}

	/// <summary>
	/// Verifies that an expired delivery is ignored and deleted.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithAnExpiredDelivery_ShouldReadTheCityAndDeleteTheRows()
	{
		var upstream = new RecordedUpstreamHandler().WithRecordedCityPdfs();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		await DeliverAsync(host, TodaysCityDocuments.Urls, TimeSpan.FromHours(25));

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded);
		upstream.Requested.Should().HaveCount(TodaysCityDocuments.StreetListUrls.Count);
		(await host.CountAsync(DeliveredCount)).Should().Be(0);
	}

	/// <summary>
	/// Verifies that the guard still refuses dropped streets from a delivery, and that the delivery is then kept without a documents check.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheDeliveredListDropsStreets_ShouldFailAndKeepTheDelivery()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());
		await DeliverAsync(host, TodaysCityDocuments.Urls, TimeSpan.Zero, url => url.EndsWith(PentagoneFile, StringComparison.Ordinal)
			? RecordedCityDocuments.Read(url.Replace(PentagoneFile, "NORD_2.pdf", StringComparison.Ordinal))
			: null);

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Refresh.CitySectorStreetsDropped");
		(await host.CountAsync(DeliveredCount)).Should().Be(TodaysCityDocuments.Urls.Count);
		(await host.OutboxAsync("RefreshRequested")).Should().Be(0);
	}

	/// <summary>
	/// Verifies that a documents check that runs before the rebuild keeps the delivery, that the rebuild then uses it, and that the
	/// check the rebuild asks for deletes it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RunCityDocuments_BeforeTheRebuild_ShouldKeepTheDeliveryForIt()
	{
		var upstream = new RecordedUpstreamHandler();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		await DeliverAsync(host, TodaysCityDocuments.Urls, TimeSpan.Zero);

		var check = await host.RunCityDocumentsAsync();
		var keptAfterTheCheck = await host.CountAsync(DeliveredCount);
		var rebuild = await host.RunCitySectorsAsync();

		check.Value.Status.Should().Be(RunStatus.Succeeded);
		keptAfterTheCheck.Should().Be(TodaysCityDocuments.Urls.Count);
		rebuild.Value.Status.Should().Be(RunStatus.Succeeded);
		var deleted = await JobsHostHarness.WaitUntilAsync(async () => await host.CountAsync(DeliveredCount).ConfigureAwait(false) == 0, TimeSpan.FromSeconds(60));
		deleted.Should().BeTrue("the second check follows the rebuild and deletes the delivery");
		upstream.Requested.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failure of the step after a run is logged and leaves the run succeeded.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RunCityDocuments_WhenTheDeliveryCannotBeDeleted_ShouldLogAndSucceed()
	{
		using var log = new RecordingLoggerProvider();
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler(), configure: services =>
		{
			var store = services.Single(descriptor => descriptor.ServiceType == typeof(ICityDocumentUploads));
			_ = services.Replace(ServiceDescriptor.Scoped<ICityDocumentUploads>(provider => new FailingDeleteUploads((ICityDocumentUploads)store.ImplementationFactory!(provider))));
			_ = services.AddSingleton<ILoggerProvider>(log);
		});
		await DeliverAsync(host, TodaysCityDocuments.Urls, TimeSpan.Zero);
		await host.Harness.ExecuteAsync("UPDATE published_datasets SET \"VerifiedAtUtc\" = now() WHERE \"Source\" = 'CitySectors'");

		var result = await host.RunCityDocumentsAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync(DeliveredCount)).Should().Be(TodaysCityDocuments.Urls.Count);
		log.Events.Should().Contain(DeliveryNotContinuedEvent);
	}

	/// <summary>
	/// Verifies that a delivery without a document cannot be built.
	/// </summary>
	[Fact]
	public void DeliveredCityDocuments_WithoutADocument_ShouldThrow()
	{
		var build = () => new DeliveredCityDocuments([]);

		build.Should().Throw<ArgumentException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Inserts a delivery as the API would have stored it.
	/// </summary>
	/// <param name="host">The jobs host.</param>
	/// <param name="urls">The delivered addresses.</param>
	/// <param name="age">How long ago they were received.</param>
	/// <param name="replace">Gives other bytes for an address, or nothing to keep the recorded ones.</param>
	/// <returns>A task that completes when the rows exist.</returns>
	private static async Task DeliverAsync(PipelineHost host, IReadOnlyList<string> urls, TimeSpan age, Func<string, byte[]?>? replace = null)
	{
		var receivedAt = DateTimeOffset.UtcNow - age;
		foreach (var url in urls)
		{
			var content = replace?.Invoke(url)
				?? (TodaysCityDocuments.StreetListUrls.Contains(url, StringComparer.Ordinal) ? RecordedCityDocuments.Read(url) : "%PDF-1.7 agreement"u8.ToArray());
			var sql = string.Create(CultureInfo.InvariantCulture, $"INSERT INTO city_document_uploads (\"Url\", \"Content\", \"Sha256\", \"ReceivedAtUtc\") VALUES ('{url}', decode('{Convert.ToHexString(content)}', 'hex'), '{new string('0', 64)}', '{receivedAt:O}')");

			// A percent sign in the address is literal in SQL; the values come from this test only.
			await host.Harness.ExecuteAsync(sql).ConfigureAwait(false);
		}
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A store that cannot delete a delivery that was just used, so a test can show that the run still succeeds;
	///              the expired rows are still deleted.
	/// </summary>
	private sealed class FailingDeleteUploads : ICityDocumentUploads
	{
		#region Fields
		/// <summary>
		/// The real store.
		/// </summary>
		private readonly ICityDocumentUploads store;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="FailingDeleteUploads"/> class.
		/// </summary>
		/// <param name="store">The real store.</param>
		public FailingDeleteUploads(ICityDocumentUploads store)
		{
			this.store = store;
		}
		#endregion

		#region ICityDocumentUploads Implementation
		/// <inheritdoc />
		public Task<IReadOnlyList<string>> ReadAddressesAsync(DateTimeOffset moment, CancellationToken cancellationToken = default) => store.ReadAddressesAsync(moment, cancellationToken);

		/// <inheritdoc />
		public Task<IReadOnlyList<CityDocumentUpload>> ReadAsync(DateTimeOffset moment, CancellationToken cancellationToken = default) => store.ReadAsync(moment, cancellationToken);

		/// <inheritdoc />
		public Task SaveAsync(CityDocumentUpload upload, CancellationToken cancellationToken = default) => store.SaveAsync(upload, cancellationToken);

		/// <inheritdoc />
		public Task DeleteAsync(DateTimeOffset moment, CancellationToken cancellationToken = default)
		{
			return moment > DateTimeOffset.UtcNow - TimeSpan.FromHours(1)
				? throw new InvalidOperationException("The test store cannot delete.")
				: store.DeleteAsync(moment, cancellationToken);
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Records the identifiers of the logged events, so a test can show that a failure was logged.
	/// </summary>
	private sealed class RecordingLoggerProvider : ILoggerProvider, ILogger
	{
		#region Fields
		/// <summary>
		/// The identifiers, in the order they were logged.
		/// </summary>
		private readonly ConcurrentQueue<int> events = new();
		#endregion

		#region Properties
		/// <summary>
		/// Gets the identifiers of the logged events.
		/// </summary>
		public IReadOnlyList<int> Events => [.. events];
		#endregion

		#region ILoggerProvider Implementation
		/// <inheritdoc />
		public ILogger CreateLogger(string categoryName) => this;

		/// <inheritdoc />
		public void Dispose()
		{
		}
		#endregion

		#region ILogger Implementation
		/// <inheritdoc />
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		/// <inheritdoc />
		public bool IsEnabled(LogLevel logLevel) => true;

		/// <inheritdoc />
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => events.Enqueue(eventId.Id);
		#endregion
	}
	#endregion
}
