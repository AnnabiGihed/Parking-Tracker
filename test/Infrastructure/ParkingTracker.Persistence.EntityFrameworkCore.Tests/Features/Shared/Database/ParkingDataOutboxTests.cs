using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Npgsql;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Application.Abstractions;
using Pivot.Framework.Domain.DomainEvents;
using Pivot.Framework.Domain.Primitives;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;
using Pivot.Framework.Infrastructure.Abstraction.Outbox.Models;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the outbox the unit of work writes (ADR-0012) on a real PostGIS server, through the registrations of
///              <see cref="PersistenceServiceCollectionExtensions.AddParkingDataPersistence"/>: saving an aggregate that raised a
///              domain event writes exactly one outbox row in the same transaction, with the event type and the payload the
///              Newtonsoft round trip of the domain tests expects; a save that fails writes none; a save without events writes
///              none; and the registration neither drains the outbox nor registers a publisher.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ParkingDataOutboxTests
{
	#region Static Instances
	/// <summary>
	/// The serializer settings of Pivot's outbox, the same the domain tests use for the round trip.
	/// </summary>
	private static readonly JsonSerializerSettings OutboxSettings = new()
	{
		TypeNameHandling = TypeNameHandling.None,
		ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
		Formatting = Formatting.None,
	};
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDataOutboxTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ParkingDataOutboxTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Outbox Tests
	/// <summary>
	/// Verifies that a schedule change writes one outbox row with the event type and a payload that restores the event.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_ScheduleChange_ShouldWriteOneOutboxRowWithTheEvent()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var area = CoverageArea.Create(AreaCode.Create("ixelles").Value, AreaKind.Municipality).Value;
		(await AddAsync(connection, area)).IsSuccess.Should().BeTrue();

		var (result, raised) = await ChangeScheduleAsync(connection, area.Id);

		result.IsSuccess.Should().BeTrue();
		var rows = await ReadOutboxAsync(connection);
		var row = rows.Should().ContainSingle().Which;
		row.EventType.Should().Be(typeof(CoverageAreaScheduleChangedDomainEvent).AssemblyQualifiedName);
		row.Processed.Should().BeFalse();
		row.RetryCount.Should().Be(0);
		var restored = (DomainEvent)JsonConvert.DeserializeObject(row.Payload!, typeof(CoverageAreaScheduleChangedDomainEvent), OutboxSettings)!;
		restored.Should().Be(raised);
		restored.Id.Should().Be(raised.Id);
	}

	/// <summary>
	/// Verifies that the outbox row and the aggregate change are one transaction: a save that fails on the aggregate leaves no outbox row.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_FailingSave_ShouldWriteNoOutboxRow()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		(await AddAsync(connection, CoverageArea.Create(AreaCode.Create("ixelles").Value, AreaKind.Municipality).Value)).IsSuccess.Should().BeTrue();
		var duplicate = CoverageArea.Create(AreaCode.Create("ixelles").Value, AreaKind.Municipality).Value;
		duplicate.ChangeSchedule(RefreshJob.Daily, RefreshSchedule.Create("45 3 * * *", true).Value, ParkingDataTestSupport.Start);
		duplicate.GetDomainEvents().Should().ContainSingle();

		var result = await AddAsync(connection, duplicate);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(ParkingDataUnitOfWork.DatabaseError);
		(await ReadOutboxAsync(connection)).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a save of an aggregate that raised no event writes no outbox row.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_WithoutEvents_ShouldWriteNoOutboxRow()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);

		var result = await AddAsync(connection, CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value);

		result.IsSuccess.Should().BeTrue();
		(await ReadOutboxAsync(connection)).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the audit of an added aggregate is stamped with the actor the host names.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_NewArea_ShouldStampTheAuditWithTheActorOfTheHost()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var area = CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;
		(await AddAsync(connection, area)).IsSuccess.Should().BeTrue();

		using var context = ParkingDataTestSupport.CreateContext(connection);
		var stored = await context.Set<CoverageArea>().SingleAsync();

		stored.Audit.Should().NotBeNull();
		stored.Audit.CreatedBy.Should().Be(ParkingDataTestSupport.Actor);
	}
	#endregion

	#region Registration Tests
	/// <summary>
	/// Verifies that the registration brings no message publisher, no outbox draining and no hosted service, so the API never drains.
	/// </summary>
	[Fact]
	public void AddParkingDataPersistence_ShouldNotRegisterAPublisherOrADrain()
	{
		var services = new ServiceCollection();
		services.AddParkingDataPersistence("Host=localhost;Database=parking;Username=u;Password=p");

		var names = services.SelectMany(descriptor => new[] { descriptor.ServiceType.FullName, descriptor.ImplementationType?.FullName }).Where(name => name is not null).ToList();

		names.Should().NotContain(name => name.Contains("MessagePublisher", StringComparison.Ordinal) || name.Contains("Drain", StringComparison.Ordinal) || name.Contains("OutboxPublisherService", StringComparison.Ordinal));
		services.Should().NotContain(descriptor => descriptor.ServiceType.FullName == "Microsoft.Extensions.Hosting.IHostedService");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Adds a new area through the repository and saves it through the unit of work of a scope built from the real registrations.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="area">The new area.</param>
	/// <returns>The result of the save.</returns>
	private static async Task<Result> AddAsync(string connection, CoverageArea area)
	{
		using var provider = BuildProvider(connection);
		using var scope = provider.CreateScope();
		await scope.ServiceProvider.GetRequiredService<ICoverageAreaRepository>().AddAsync(area).ConfigureAwait(false);
		return await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Loads a saved area, changes its daily schedule and saves it, in a scope built from the real registrations.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="id">The identifier of the area.</param>
	/// <returns>The result of the save and the event the change raised.</returns>
	private static async Task<(Result Result, IDomainEvent Raised)> ChangeScheduleAsync(string connection, CoverageAreaId id)
	{
		using var provider = BuildProvider(connection);
		using var scope = provider.CreateScope();
		var area = (await scope.ServiceProvider.GetRequiredService<ICoverageAreaRepository>().FindByIdAsync(id).ConfigureAwait(false))!;
		area.ChangeSchedule(RefreshJob.Daily, RefreshSchedule.Create("45 3 * * *", true).Value, ParkingDataTestSupport.Start).IsSuccess.Should().BeTrue();
		var raised = area.GetDomainEvents().Should().ContainSingle().Which;
		var result = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync().ConfigureAwait(false);
		area.GetDomainEvents().Should().BeEmpty("the unit of work clears the events after a successful save");
		return (result, raised);
	}

	/// <summary>
	/// Builds the container a host has: logging, the actor provider the host owns, and the persistence registrations.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <returns>The service provider.</returns>
	private static ServiceProvider BuildProvider(string connection)
	{
		var services = new ServiceCollection();
		_ = services.AddLogging();
		_ = services.AddSingleton<ICurrentUserProvider>(new ParkingDataTestSupport.FixedUser());
		_ = services.AddParkingDataPersistence(connection);
		return services.BuildServiceProvider();
	}

	/// <summary>
	/// Reads every outbox row.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <returns>The rows.</returns>
	private static async Task<List<OutboxMessage>> ReadOutboxAsync(string connection)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await context.Set<OutboxMessage>().AsNoTracking().ToListAsync().ConfigureAwait(false);
	}
	#endregion
}
