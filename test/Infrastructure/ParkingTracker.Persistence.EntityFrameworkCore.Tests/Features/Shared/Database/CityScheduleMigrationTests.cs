using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the data migration ReadCityDocumentsMonthly on a real PostGIS server: it moves the two jobs that download the
///              City's documents to once a month (ADR-0052), and leaves every other schedule and one an admin changed alone.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CityScheduleMigrationTests
{
	#region Constants
	/// <summary>
	/// The migration before the one under test.
	/// </summary>
	private const string PreviousMigration = "_AddVehicleModelsReference";

	/// <summary>
	/// Lists every stored schedule as area, job, cron expression and enabled flag.
	/// </summary>
	private const string SchedulesSql = "SELECT a.\"Code\" || '|' || s.key || '|' || (s.value ->> 'Cron') || '|' || (s.value ->> 'Enabled') AS \"Value\" FROM coverage_areas a, jsonb_each(a.\"Schedules\") s";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityScheduleMigrationTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CityScheduleMigrationTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Migration Tests
	/// <summary>
	/// Verifies that both default schedules become monthly, keep their enabled flag, and that the other jobs keep their schedule.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadCityDocumentsMonthly_WithTheDefaultSchedules_ShouldMakeBothMonthly()
	{
		await using var context = await CreatePreviousDatabaseAsync();
		await AddAreaAsync(context, "bruxelles", """{"Daily":{"Cron":"45 2 * * *","Enabled":true},"CityDocuments":{"Cron":"20 */6 * * *","Enabled":false}}""");
		await AddAreaAsync(context, "region", """{"Daily":{"Cron":"30 2 * * *","Enabled":true},"CitySectors":{"Cron":"30 4 * * *","Enabled":true}}""");

		await context.Database.MigrateAsync();

		(await SchedulesAsync(context)).Should().BeEquivalentTo("bruxelles|Daily|45 2 * * *|true", "bruxelles|CityDocuments|20 6 1 * *|false", "region|Daily|30 2 * * *|true", "region|CitySectors|30 4 1 * *|true");
	}

	/// <summary>
	/// Verifies that the schedules an admin changed stay as they are.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadCityDocumentsMonthly_WithChangedSchedules_ShouldKeepThem()
	{
		await using var context = await CreatePreviousDatabaseAsync();
		await AddAreaAsync(context, "bruxelles", """{"CityDocuments":{"Cron":"0 7 * * 1","Enabled":true}}""");
		await AddAreaAsync(context, "region", """{"CitySectors":{"Cron":"0 5 * * 1","Enabled":true}}""");

		await context.Database.MigrateAsync();

		(await SchedulesAsync(context)).Should().BeEquivalentTo("bruxelles|CityDocuments|0 7 * * 1|true", "region|CitySectors|0 5 * * 1|true");
	}

	/// <summary>
	/// Verifies that reverting the migration restores the former default schedules.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadCityDocumentsMonthly_Reverted_ShouldRestoreTheFormerSchedules()
	{
		await using var context = await CreatePreviousDatabaseAsync();
		await AddAreaAsync(context, "bruxelles", """{"CityDocuments":{"Cron":"20 */6 * * *","Enabled":true}}""");
		await AddAreaAsync(context, "region", """{"CitySectors":{"Cron":"30 4 * * *","Enabled":true}}""");
		await context.Database.MigrateAsync();

		await MigrateToPreviousAsync(context);

		(await SchedulesAsync(context)).Should().BeEquivalentTo("bruxelles|CityDocuments|20 */6 * * *|true", "region|CitySectors|30 4 * * *|true");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a database at the migration before the one under test.
	/// </summary>
	/// <returns>The context on the database.</returns>
	private async Task<ParkingDataDbContext> CreatePreviousDatabaseAsync()
	{
		var database = await server.CreateEmptyDatabaseAsync().ConfigureAwait(false);
		var context = ParkingDataTestSupport.CreateContext(database.AdminConnectionString);
		await MigrateToPreviousAsync(context).ConfigureAwait(false);
		return context;
	}

	/// <summary>
	/// Moves the database, forwards or back, to the migration before the one under test.
	/// </summary>
	/// <param name="context">The context on the database.</param>
	/// <returns>A task that completes when the database is there.</returns>
	private static Task MigrateToPreviousAsync(ParkingDataDbContext context)
	{
		return context.GetService<IMigrator>().MigrateAsync(context.Database.GetMigrations().Single(name => name.EndsWith(PreviousMigration, StringComparison.Ordinal)));
	}

	/// <summary>
	/// Stores an area with its schedules.
	/// </summary>
	/// <param name="context">The context on the database.</param>
	/// <param name="code">The code of the area.</param>
	/// <param name="schedules">The schedules, as the JSON the column holds.</param>
	/// <returns>A task that completes when the row is written.</returns>
	private static async Task AddAreaAsync(ParkingDataDbContext context, string code, string schedules)
	{
		_ = await context.Database.ExecuteSqlAsync($"INSERT INTO coverage_areas (\"Id\", \"Code\", \"Kind\", \"Schedules\", \"IsDeleted\", \"Version\") VALUES ({Guid.NewGuid()}, {code}, 'Municipality', {schedules}::jsonb, false, 1)").ConfigureAwait(false);
	}

	/// <summary>
	/// Reads every stored schedule.
	/// </summary>
	/// <param name="context">The context on the database.</param>
	/// <returns>The schedules, in no particular order.</returns>
	private static Task<List<string>> SchedulesAsync(ParkingDataDbContext context) => context.Database.SqlQueryRaw<string>(SchedulesSql).ToListAsync();
	#endregion
}
