using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.FinishRefreshRun;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.RefreshJobs.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Starts the real jobs host with the recorded upstream in place of the network, a page size of two and a request limit
///              of 300 milliseconds, on a database under the rights of <c>pt_jobs</c>, and runs the plans of the region and of the City of Brussels on it. The tests
///              read what the run left in the database as the superuser.
/// </summary>
internal sealed class PipelineHost : IAsyncDisposable
{
	#region Constants
	/// <summary>
	/// A schedule that never matches (31 February), so that no recurring job fires during a test.
	/// </summary>
	public const string NeverCron = "0 0 31 2 *";

	/// <summary>
	/// Gives every schedule of a coverage area <see cref="NeverCron"/> at the moment it is stored. The host creates the areas and registers
	/// their jobs while it starts, so a change after the start would leave the real schedules active for a moment, and a test that
	/// starts on the minute of such a job would see it run too.
	/// </summary>
	private const string NeverFireSql = $$"""
		CREATE FUNCTION never_fire() RETURNS trigger LANGUAGE plpgsql AS $body$
		BEGIN
			NEW."Schedules" := COALESCE((SELECT jsonb_object_agg(key, jsonb_set(value, '{Cron}', '"{{NeverCron}}"')) FROM jsonb_each(NEW."Schedules")), NEW."Schedules");
			RETURN NEW;
		END
		$body$;
		CREATE TRIGGER never_fire BEFORE INSERT OR UPDATE ON coverage_areas FOR EACH ROW EXECUTE FUNCTION never_fire();
		""";
	#endregion

	#region Fields
	/// <summary>
	/// The host and its database.
	/// </summary>
	private readonly JobsHostHarness harness;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PipelineHost"/> class.
	/// </summary>
	/// <param name="harness">The host and its database.</param>
	/// <param name="upstream">The recorded upstream.</param>
	private PipelineHost(JobsHostHarness harness, RecordedUpstreamHandler upstream)
	{
		this.harness = harness;
		Upstream = upstream;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the recorded upstream.
	/// </summary>
	public RecordedUpstreamHandler Upstream { get; }

	/// <summary>
	/// Gets the harness of the host.
	/// </summary>
	public JobsHostHarness Harness => harness;

	/// <summary>
	/// Gets the services of the running host.
	/// </summary>
	public IServiceProvider Services => harness.Host.Services;
	#endregion

	#region Factory Methods
	/// <summary>
	/// Starts the host.
	/// </summary>
	/// <param name="server">The shared server.</param>
	/// <param name="upstream">The recorded upstream.</param>
	/// <param name="maxPages">The page limit of a layer.</param>
	/// <param name="configure">Adds to the services of the host, or <see langword="null"/>.</param>
	/// <returns>The started host.</returns>
	public static async Task<PipelineHost> StartAsync(PostgisServer server, RecordedUpstreamHandler upstream, int maxPages = 50, Action<IServiceCollection>? configure = null)
	{
		var prepared = await JobsHostHarness.PrepareAsync(server, services =>
		{
			_ = services.PostConfigure<RefreshJobsOptions>(options =>
			{
				options.Upstream.PageSize = 2;
				options.Upstream.MaxPages = maxPages;
				options.Upstream.MaxResponseBytes = 1_048_576;
				options.HeartbeatCron = NeverCron;
				options.CleanupCron = NeverCron;
				options.AvailabilitySegmentsCron = NeverCron;
				options.AvailabilityCleanupCron = NeverCron;
				options.OccupiedSpacesCleanupCron = NeverCron;
			});
			services.Replace(ServiceDescriptor.Singleton(new SourceTimeouts(TimeSpan.FromMilliseconds(300), TimeSpan.FromSeconds(30))));
			_ = services.AddHttpClient("upstream").ConfigurePrimaryHttpMessageHandler(() => upstream);
			configure?.Invoke(services);
		}).ConfigureAwait(false);

		await prepared.ExecuteAsync(NeverFireSql).ConfigureAwait(false);
		await prepared.StartAsync().ConfigureAwait(false);
		return new PipelineHost(prepared, upstream);
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Runs the daily plan of the region once.
	/// </summary>
	/// <param name="retryOf">The run to retry, or <see langword="null"/> for a scheduled run.</param>
	/// <param name="started">Receives the identifier of the run once it started, or <see langword="null"/>.</param>
	/// <returns>How the run ended.</returns>
	public Task<Result<FinishedRun>> RunRegionAsync(Guid? retryOf = null, Action<Guid>? started = null) => RunAsync(RefreshPlan.Region, retryOf, started);

	/// <summary>
	/// Runs the daily plan of the City of Brussels once.
	/// </summary>
	/// <returns>How the run ended.</returns>
	public Task<Result<FinishedRun>> RunBruxellesAsync() => RunAsync(RefreshPlan.Municipality(AreaCode.Create("bruxelles").Value), null, null);

	/// <summary>
	/// Runs the City documents check of the City of Brussels once.
	/// </summary>
	/// <returns>How the run ended.</returns>
	public Task<Result<FinishedRun>> RunCityDocumentsAsync() => RunAsync(RefreshPlan.CityDocuments(AreaCode.Create("bruxelles").Value), null, null);

	/// <summary>
	/// Runs the City sectors rebuild of the region once.
	/// </summary>
	/// <returns>How the run ended.</returns>
	public Task<Result<FinishedRun>> RunCitySectorsAsync() => RunAsync(RefreshPlan.CitySectors, null, null);

	/// <summary>
	/// Runs the car models refresh of the region once.
	/// </summary>
	/// <returns>How the run ended.</returns>
	public Task<Result<FinishedRun>> RunVehicleModelsAsync() => RunAsync(RefreshPlan.VehicleModels, null, null);

	/// <summary>
	/// Runs the roadworks plan of the region once.
	/// </summary>
	/// <returns>How the run ended.</returns>
	public Task<Result<FinishedRun>> RunRoadworksAsync() => RunAsync(RefreshPlan.Roadworks, null, null);

	/// <summary>
	/// Counts the rows of a query as the superuser.
	/// </summary>
	/// <param name="sql">The query, which selects one number.</param>
	/// <returns>The number.</returns>
	public async Task<long> CountAsync(string sql) => Convert.ToInt64(await harness.ScalarAsync(sql).ConfigureAwait(false) ?? 0L, System.Globalization.CultureInfo.InvariantCulture);

	/// <summary>
	/// Counts the outbox messages of an event type.
	/// </summary>
	/// <param name="eventType">A part of the name of the event type.</param>
	/// <returns>The number of messages.</returns>
	public Task<long> OutboxAsync(string eventType) => CountAsync($"SELECT count(*) FROM \"OutboxMessages\" WHERE \"EventType\" LIKE '%{eventType}%'");
	#endregion

	#region IAsyncDisposable Implementation
	/// <inheritdoc />
	public ValueTask DisposeAsync() => harness.DisposeAsync();
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs a plan once, as a scheduled run.
	/// </summary>
	/// <param name="plan">The plan.</param>
	/// <param name="retryOf">The run to retry, if any.</param>
	/// <param name="started">Receives the identifier of the run, if any.</param>
	/// <returns>How the run ended.</returns>
	private Task<Result<FinishedRun>> RunAsync(RefreshPlan plan, Guid? retryOf, Action<Guid>? started)
	{
		var pipeline = harness.Host.Services.GetRequiredService<RefreshPipeline>();
		return pipeline.RunAsync(plan, retryOf is null ? RunTrigger.Scheduled : RunTrigger.Retry, retryOf, id => started?.Invoke(id), CancellationToken.None);
	}
	#endregion
}
