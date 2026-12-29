using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Administration.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.CityDocuments.Abstractions;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.AccountResources;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.Erasure;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.Maintenance;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.Preferences;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.SignIn;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Administration;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CarSharing;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CityDocuments;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CoverageAreas;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.OccupiedSpaces;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.RefreshRuns;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using Pivot.Framework.Application.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Infrastructure.Abstraction.Inbox;
using Pivot.Framework.Infrastructure.Abstraction.Inbox.Repositories;
using Pivot.Framework.Infrastructure.Abstraction.Outbox.DomainEventPublisher;
using Pivot.Framework.Infrastructure.Abstraction.Outbox.Repositories;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Inbox;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Inbox.Behaviors;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Inbox.Repositories;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Outbox.Publisher;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Outbox.Repositories;
using Pivot.Framework.Infrastructure.Persistence.PostgreSQL.Extensions;

namespace ParkingTracker.Persistence.EntityFrameworkCore;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the server database context for a host: Pivot's PostgreSQL registration plus NetTopologySuite, so the
///              spatial types that the next stages store map to PostGIS geometry. It registers the unit of work with Pivot's
///              outbox writer (ADR-0012): domain events are written to the outbox in the same save, and nothing is drained,
///              published or hosted here; the Jobs host adds the draining. The host must register
///              <see cref="ICurrentUserProvider"/>, which names the actor of the audit. The API host also calls
///              <see cref="AddParkingDataIdempotentCommands"/>, which adds Pivot's inbox and the behavior that makes a command with an
///              idempotency key run once. Hosts never migrate (ADR-0023); the migration bundle does.
/// </summary>
public static class PersistenceServiceCollectionExtensions
{
	#region Public Methods
	/// <summary>
	/// Registers <see cref="ParkingDataDbContext"/> on the given connection string.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="connectionString">The PostgreSQL connection string.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="connectionString"/> is <see langword="null"/> or blank.</exception>
	public static IServiceCollection AddParkingDataPersistence(this IServiceCollection services, string connectionString)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
		_ = services.AddPostgreSqlContext<ParkingDataDbContext>(
			connectionString,
			options => options.UseNpgsql(connectionString, npgsql => npgsql.UseNetTopologySuite()));
		_ = services.AddScoped<IUserAccountRepository>(provider => new UserAccountRepository(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAccountPreferencesRepository>(provider => new AccountPreferencesRepository(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAccountResourceRepository<AccountCard>>(provider => new AccountResourceRepository<AccountCard>(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAccountResourceRepository<AccountPlaces>>(provider => new AccountResourceRepository<AccountPlaces>(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAccountResourceRepository<AccountParkingSession>>(provider => new AccountResourceRepository<AccountParkingSession>(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAccountResourceRepository<AccountVehicle>>(provider => new AccountResourceRepository<AccountVehicle>(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<ICarShareRepository>(provider => new CarShareRepository(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAccountMaintenanceLock>(provider => new AccountMaintenanceLock(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAccountMaintenanceStore>(provider => new AccountMaintenanceStore(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<ICityDocumentUploads>(provider => new CityDocumentUploadStore(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<ICoverageAreaRepository>(provider => new CoverageAreaRepository(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IRefreshRunRepository>(provider => new RefreshRunRepository(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IDatasetSnapshotRepository>(provider => new DatasetSnapshotRepository(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<ISnapshotRowStager>(provider => new SnapshotRowStager(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IPublicationTransactions>(provider => new PublicationTransactions(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IExpiredDataCleaner>(provider => new ExpiredDataCleaner(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IPublishedDataReader>(provider => new PublishedDataReader(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAvailabilitySegmentStore>(provider => new AvailabilitySegmentStore(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAvailabilityCountStore>(provider => new AvailabilityCountStore(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAvailabilityAccountReader>(provider => new AvailabilityAccountReader(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IOccupiedSpaceStore>(provider => new OccupiedSpaceStore(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IAdminReader>(provider => new AdminReader(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IOutboxRepository<ParkingDataDbContext>>(provider => new OutboxRepository<ParkingDataDbContext>(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IDomainEventPublisher<ParkingDataDbContext>>(provider => new DomainEventPublisher<ParkingDataDbContext>(
			provider.GetRequiredService<IOutboxRepository<ParkingDataDbContext>>(),
			provider.GetRequiredService<ILogger<DomainEventPublisher<ParkingDataDbContext>>>()));
		_ = services.AddScoped<IUnitOfWork>(provider => new ParkingDataUnitOfWork(
			provider.GetRequiredService<ParkingDataDbContext>(),
			provider.GetRequiredService<ICurrentUserProvider>(),
			provider.GetRequiredService<IDomainEventPublisher<ParkingDataDbContext>>(),
			provider.GetRequiredService<ILogger<ParkingDataUnitOfWork>>()));
		_ = services.AddScoped<ISignInChallengeStore>(provider => new SignInChallengeStore(provider.GetRequiredService<ParkingDataDbContext>()));
		_ = services.AddScoped<IErasureLog>(provider => new ErasureLog(provider.GetRequiredService<ParkingDataDbContext>()));
		return services;
	}

	/// <summary>
	/// Registers Pivot's inbox on <see cref="ParkingDataDbContext"/> and the pipeline behavior that answers success, without running
	/// the handler, to a command with an idempotency key (<c>IIdempotentCommand</c>) that the inbox has recorded. The behavior records
	/// the key after a successful handler, in the same database. The jobs host registers the inbox itself, for its outbox drain, and
	/// does not need the behavior.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingDataIdempotentCommands(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		services.TryAddScoped(typeof(IInboxRepository<>), typeof(InboxRepository<>));
		services.TryAddScoped<IInboxService, InboxService<ParkingDataDbContext>>();
		_ = services.AddTransient(typeof(IPipelineBehavior<,>), typeof(IdempotentCommandBehavior<,>));
		return services;
	}
	#endregion
}
