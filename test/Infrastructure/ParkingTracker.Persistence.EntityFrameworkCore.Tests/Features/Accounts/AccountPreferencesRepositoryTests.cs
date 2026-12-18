using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.Preferences;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <c>account_preferences</c> and <see cref="AccountPreferencesRepository"/> on a real PostGIS server
///              (ADR-0044): the round trip of the language as its code, the replacement, the foreign key that refuses preferences
///              without an account, one row per account, the cascade of an account delete, and the rights of the API role.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AccountPreferencesRepositoryTests
{
	#region Static Instances
	/// <summary>
	/// The moment of the sign-in in the tests.
	/// </summary>
	private static readonly DateTimeOffset Start = new(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// The day of the first write in the tests.
	/// </summary>
	private static readonly DateOnly Today = new(2026, 12, 10);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountPreferencesRepositoryTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AccountPreferencesRepositoryTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Round Trip Tests
	/// <summary>
	/// Verifies that the preferences come back as saved, and that the language is stored as its two-letter code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Preferences_ShouldRoundTripAsTheLanguageCode()
	{
		var database = await CreateMigratedDatabaseAsync();
		var accountId = await SaveAccountAsync(database, 'a');
		await SavePreferencesAsync(database, accountId, AppLanguage.Dutch);

		await using var read = CreateContext(database.OwnerConnectionString);
		var loaded = await new AccountPreferencesRepository(read).FindByIdAsync(accountId);

		loaded.Should().NotBeNull();
		loaded.Language.Should().Be(AppLanguage.Dutch);
		loaded.UpdatedOn.Should().Be(Today);
		(await read.Database.SqlQueryRaw<string>("SELECT \"Language\" AS \"Value\" FROM account_preferences").ToListAsync()).Should().Equal("nl");
		(await new AccountPreferencesRepository(read).FindByIdAsync(UserAccountId.New())).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a replacement is stored and that the last write wins.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Replace_ShouldStoreTheLastLanguage()
	{
		var database = await CreateMigratedDatabaseAsync();
		var accountId = await SaveAccountAsync(database, 'a');
		await SavePreferencesAsync(database, accountId, AppLanguage.English);
		await using (var context = CreateContext(database.OwnerConnectionString))
		{
			var stored = (await new AccountPreferencesRepository(context).FindByIdAsync(accountId))!;
			stored.ChangeLanguage(AppLanguage.French, Today.AddDays(1));
			_ = await context.SaveChangesAsync();
		}

		await using var read = CreateContext(database.OwnerConnectionString);
		var loaded = (await new AccountPreferencesRepository(read).FindByIdAsync(accountId))!;
		loaded.Language.Should().Be(AppLanguage.French);
		loaded.UpdatedOn.Should().Be(Today.AddDays(1));
	}
	#endregion

	#region Constraint Tests
	/// <summary>
	/// Verifies that preferences of an account that does not exist are refused by the foreign key, and that an account has one row only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Add_WithoutAccountOrTwice_ShouldViolateAKey()
	{
		var database = await CreateMigratedDatabaseAsync();
		var accountId = await SaveAccountAsync(database, 'a');
		await SavePreferencesAsync(database, accountId, AppLanguage.English);
		await using var orphan = CreateContext(database.OwnerConnectionString);
		await new AccountPreferencesRepository(orphan).AddAsync(AccountPreferences.Create(UserAccountId.New(), AppLanguage.English, Today));
		await using var twice = CreateContext(database.OwnerConnectionString);
		await new AccountPreferencesRepository(twice).AddAsync(AccountPreferences.Create(accountId, AppLanguage.French, Today));

		var orphanSave = async () => await orphan.SaveChangesAsync().ConfigureAwait(false);
		var twiceSave = async () => await twice.SaveChangesAsync().ConfigureAwait(false);

		(await orphanSave.Should().ThrowAsync<DbUpdateException>()).Which.InnerException.Should().BeOfType<PostgresException>()
			.Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
		(await twiceSave.Should().ThrowAsync<DbUpdateException>()).Which.InnerException.Should().BeOfType<PostgresException>()
			.Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
	}
	#endregion

	#region Delete Tests
	/// <summary>
	/// Verifies that deleting an account removes its preferences through the cascade and leaves the preferences of another account.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Delete_Account_ShouldCascadeToItsPreferences()
	{
		var database = await CreateMigratedDatabaseAsync();
		var accountId = await SaveAccountAsync(database, 'a');
		var otherId = await SaveAccountAsync(database, 'b');
		await SavePreferencesAsync(database, accountId, AppLanguage.French);
		await SavePreferencesAsync(database, otherId, AppLanguage.Dutch);
		await using (var connection = new NpgsqlConnection(database.OwnerConnectionString))
		{
			await connection.OpenAsync();
			await using var command = new NpgsqlCommand("DELETE FROM user_accounts WHERE \"Id\" = @id", connection);
			command.Parameters.AddWithValue("id", accountId.Value);
			(await command.ExecuteNonQueryAsync()).Should().Be(1);
		}

		await using var read = CreateContext(database.OwnerConnectionString);
		(await read.Set<AccountPreferences>().Select(stored => stored.Id).ToListAsync()).Should().Equal(otherId);
	}
	#endregion

	#region Role Tests
	/// <summary>
	/// Verifies that the API role can select, insert, update and delete in the preferences table.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApiRole_OnThePreferencesTable_ShouldSelectInsertUpdateAndDelete()
	{
		var database = await CreateMigratedDatabaseAsync();
		await using var connection = new NpgsqlConnection(database.ApiConnectionString);
		await connection.OpenAsync();
		var statements = new[]
		{
			$"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ('{Guid.Empty:D}', '{new string('a', 64)}', '2026-12-10', '2026-12-10', 0)",
			$"INSERT INTO account_preferences (\"Id\", \"Language\", \"UpdatedOn\") VALUES ('{Guid.Empty:D}', 'fr', '2026-12-10')",
			"UPDATE account_preferences SET \"Language\" = 'nl'",
			"SELECT count(*) FROM account_preferences",
			"DELETE FROM account_preferences",
			"DELETE FROM user_accounts",
		};

		foreach (var statement in statements)
		{
			await using var command = new NpgsqlCommand(statement, connection);
			var act = async () => await command.ExecuteNonQueryAsync().ConfigureAwait(false);
			await act.Should().NotThrowAsync($"the API role runs: {statement}");
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a database laid out like the server and migrates it as the owner role.
	/// </summary>
	/// <returns>The database.</returns>
	private async Task<TestDatabase> CreateMigratedDatabaseAsync()
	{
		var database = await server.CreateDatabaseWithRolesAsync().ConfigureAwait(false);
		using var context = CreateContext(database.OwnerConnectionString);
		await context.Database.MigrateAsync().ConfigureAwait(false);
		return database;
	}

	/// <summary>
	/// Saves an account.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <param name="subject">The character of the subject hash.</param>
	/// <returns>The identifier of the account.</returns>
	private static async Task<UserAccountId> SaveAccountAsync(TestDatabase database, char subject)
	{
		var account = UserAccount.Create(SubjectHash.Create(new string(subject, 64)).Value, Start);
		using var context = CreateContext(database.OwnerConnectionString);
		await new UserAccountRepository(context).AddAsync(account).ConfigureAwait(false);
		await context.SaveChangesAsync().ConfigureAwait(false);
		return account.Id;
	}

	/// <summary>
	/// Saves the preferences of an account.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <param name="accountId">The account.</param>
	/// <param name="language">The language.</param>
	/// <returns>A task that completes when the preferences are saved.</returns>
	private static async Task SavePreferencesAsync(TestDatabase database, UserAccountId accountId, AppLanguage language)
	{
		using var context = CreateContext(database.OwnerConnectionString);
		await new AccountPreferencesRepository(context).AddAsync(AccountPreferences.Create(accountId, language, Today)).ConfigureAwait(false);
		await context.SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Builds the context the way the design-time factory does, on the given connection string.
	/// </summary>
	/// <param name="connectionString">The connection string.</param>
	/// <returns>The context.</returns>
	private static ParkingDataDbContext CreateContext(string connectionString)
	{
		var options = new DbContextOptionsBuilder<ParkingDataDbContext>()
			.UseNpgsql(connectionString, npgsql => npgsql.UseNetTopologySuite())
			.Options;
		return new ParkingDataDbContext(options);
	}
	#endregion
}
