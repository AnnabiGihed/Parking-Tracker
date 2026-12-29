using Hangfire;
using ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;
using Pivot.Framework.Application.Abstractions.Messaging;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ParkingTracker.Backend.Application;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Services;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Persistence.EntityFrameworkCore;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.RefreshJobs.Features.Availability;
using ParkingTracker.RefreshJobs.Features.CarSharing;
using ParkingTracker.RefreshJobs.Features.Cleanup;
using ParkingTracker.RefreshJobs.Features.CitySectors;
using ParkingTracker.RefreshJobs.Features.DeadMan;
using ParkingTracker.RefreshJobs.Features.Events;
using ParkingTracker.RefreshJobs.Features.Heartbeat;
using ParkingTracker.RefreshJobs.Features.OccupiedSpaces;
using ParkingTracker.RefreshJobs.Features.Refresh;
using ParkingTracker.RefreshJobs.Features.Scheduling;
using ParkingTracker.RefreshJobs.Features.Startup;
using ParkingTracker.RefreshJobs.Features.Upstream;
using ParkingTracker.RefreshJobs.Features.VehicleModels;
using ParkingTracker.ServiceDefaults.Features.Hosting;
using Pivot.Framework.Application.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging.Events;
using Pivot.Framework.Infrastructure.Abstraction.Outbox.DrainMode;
using Pivot.Framework.Infrastructure.Messaging.EntityFrameworkCore.Extensions;
using Pivot.Framework.Infrastructure.Messaging.EntityFrameworkCore.Inbox.Extensions;
using Pivot.Framework.Infrastructure.Messaging.EntityFrameworkCore.Outbox.Extensions;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.DomainEvents;

namespace ParkingTracker.RefreshJobs.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The composition of the jobs host (ADR-0012, ADR-0049, ADR-0035), a Generic Host with no HTTP endpoint. The
///              registrations: the service defaults, the settings with their validator, the connection string (from configuration
///              or the secret file of the server), the database context, the use cases, the in-process outbox drain with its
///              inbox, the Hangfire storage, the upstream clients and the refresh pipeline with its jobs, the start-up work and the
///              Hangfire server with two workers. Hosted services start in
///              registration order, and the start-up work comes first, so it ends before Hangfire and the drain run.
/// </summary>
public static class RefreshJobsHostExtensions
{
	#region Constants
	/// <summary>
	/// The folder where the server mounts its secrets as one file per key, named like the configuration key with "__" for ":".
	/// </summary>
	public const string SecretsDirectory = "/run/secrets";

	/// <summary>
	/// The name of the connection string of the parking database.
	/// </summary>
	public const string ConnectionStringName = "ParkingData";

	/// <summary>
	/// The queue the Hangfire server works.
	/// </summary>
	private const string DefaultQueue = "default";
	#endregion

	#region Static Instances
	/// <summary>
	/// The time the host gets to stop; Docker kills the container ten seconds after the stop signal.
	/// </summary>
	private static readonly TimeSpan HostShutdownTimeout = TimeSpan.FromSeconds(9);

	/// <summary>
	/// The time the Hangfire server gets to stop its workers, within <see cref="HostShutdownTimeout"/>.
	/// </summary>
	private static readonly TimeSpan HangfireShutdownTimeout = TimeSpan.FromSeconds(7);
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers everything the jobs host needs.
	/// </summary>
	/// <param name="builder">The host application builder.</param>
	/// <returns>The same builder.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">No connection string is configured for the parking database.</exception>
	public static HostApplicationBuilder AddRefreshJobs(this HostApplicationBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		_ = builder.Configuration.AddKeyPerFile(SecretsDirectory, optional: true);
		_ = builder.AddServiceDefaults();

		var section = builder.Configuration.GetSection(RefreshJobsOptions.SectionName);
		_ = builder.Services.AddOptions<RefreshJobsOptions>().Bind(section).ValidateOnStart();
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<RefreshJobsOptions>, RefreshJobsOptionsValidator>());
		var settings = section.Get<RefreshJobsOptions>() ?? new RefreshJobsOptions();
		var connectionString = builder.Configuration.GetConnectionString(ConnectionStringName);
		if (string.IsNullOrWhiteSpace(connectionString))
		{
			throw new InvalidOperationException(
				$"The connection string '{ConnectionStringName}' is not configured: set ConnectionStrings:{ConnectionStringName} or mount it as a file in {SecretsDirectory}.");
		}

		var connectionStrings = JobsConnectionStrings.From(connectionString, settings.HangfirePoolSize);
		var services = builder.Services;
		_ = services.Configure<HostOptions>(options => options.ShutdownTimeout = HostShutdownTimeout);
		services.TryAddSingleton(TimeProvider.System);
		_ = services.AddScoped<ICurrentUserProvider, JobsCurrentUser>();
		_ = services.AddParkingDataPersistence(connectionStrings.EntityFramework);
		_ = services.AddBackendApplication();

		// The use-case assembly also registers the account handlers, whose ports only the API host implements; the container check at build time
		// (on by default in Development) needs a registration for each, so the host registers stand-ins that throw instead of switching the check off.
		_ = services.AddApiOnlyPortGuards();
		_ = services.AddDomainEventDispatcher();
		_ = services.AddInboxSupport<ParkingDataDbContext>();
		_ = services.AddInProcessMessagePublisher();
		_ = services.AddTransient<HeartbeatJob>();
		AddRefreshPipeline(services, builder.Configuration);
		_ = services.AddParkingHangfire(builder.Configuration, connectionStrings.Hangfire);

		// First hosted service: its start finishes before the Hangfire server and the outbox drain start.
		_ = services.AddHostedService<StartupWorkService>();
		_ = services.AddHangfireServer((provider, server) =>
		{
			var options = provider.GetRequiredService<IOptions<RefreshJobsOptions>>().Value;
			server.WorkerCount = options.WorkerCount;
			server.ServerName = options.ServerName;
			server.Queues = [DefaultQueue];
			server.ShutdownTimeout = HangfireShutdownTimeout;
		});
		_ = services.AddOutboxDraining<ParkingDataDbContext>(drain =>
		{
			drain.Mode = OutboxDrainMode.BackgroundPolling;
			drain.PollingInterval = settings.Outbox.PollingInterval;
			drain.BatchSize = settings.Outbox.BatchSize;
		});

		// The failure event is an integration event, which the in-process publisher refuses: it would be retried and then dead-lettered as noise.
		_ = services.ConfigureOutboxRetry(retry => retry.EmitFailureEvent = false);
		return builder;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Registers the upstream clients, the refresh pipeline, its jobs, the dead-man ping and the synchronization of the recurring jobs.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration, which holds the dead-man URLs.</param>
	private static void AddRefreshPipeline(IServiceCollection services, ConfigurationManager configuration)
	{
		_ = services.AddOptions<DeadManOptions>().Bind(configuration.GetSection(DeadManOptions.SectionName)).PostConfigure(options => options.ReadMissingFrom(SecretsDirectory));
		_ = services.AddUpstreamClients();
		_ = services.AddSingleton<UpstreamHostGate>();
		_ = services.AddSingleton<UpstreamPageReader>();
		_ = services.AddSingleton<ReferenceDataSeeder>();
		_ = services.AddSingleton<CityDocumentSources>();
		_ = services.AddSingleton<PublishedCitySectors>();
		_ = services.AddSingleton<CityDeliveries>();
		_ = services.AddSingleton<PublishedVehicleMakes>();
		_ = services.AddSingleton<VehicleModelsDownloads>();
		_ = services.AddSingleton<SourceDownloads>();
		_ = services.AddSingleton<DeadManPinger>();
		_ = services.AddSingleton<RefreshPipeline>();
		_ = services.AddSingleton<RefreshJobRunner>();
		_ = services.AddTransient<RegionRefreshJob>();
		_ = services.AddTransient<MunicipalityRefreshJob>();
		_ = services.AddTransient<RoadworksRefreshJob>();
		_ = services.AddTransient<CityDocumentsCheckJob>();
		_ = services.AddTransient<CitySectorsRefreshJob>();
		_ = services.AddTransient<VehicleModelsRefreshJob>();
		_ = services.AddTransient<SnapshotCleanupJob>();
		_ = services.AddTransient<AvailabilityCleanupJob>();
		_ = services.AddTransient<OccupiedSpacesCleanupJob>();
		_ = services.AddTransient<AvailabilitySegmentsJob>();
		_ = services.AddSingleton<IAvailabilitySettings, JobsAvailabilitySettings>();
		_ = services.AddSingleton<IOccupiedSpaceSettings, JobsOccupiedSpaceSettings>();
		_ = services.AddSingleton<ICarSharingSettings, JobsCarSharingSettings>();
		_ = services.AddSingleton<IContributionLedger, ContributionLedger>();
		_ = services.AddSingleton<IPublishedAvailability, PublishedAvailabilityState>();
		_ = services.AddSingleton<RecurringJobSynchronizer>();
		_ = services.AddTransient<INotificationHandler<DomainEventNotification<RefreshRequestedDomainEvent>>, RefreshRequestedHandler>();
		_ = services.AddTransient<INotificationHandler<DomainEventNotification<CoverageAreaScheduleChangedDomainEvent>>, CoverageAreaScheduleChangedHandler>();
		_ = services.AddTransient<INotificationHandler<DomainEventNotification<DatasetPublishedDomainEvent>>, ZonesPublishedHandler>();
	}
	#endregion
}
