using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.Maintenance;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CarSharing;
using ParkingTracker.Testing.PostgreSql;
using static ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database.ParkingDataTestSupport;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <c>car_shares</c> and <see cref="CarShareRepository"/> on a real PostGIS server (ADR-0058): the round
///              trip, the lookups, one code only once, the constraints, the cascade from both accounts and the rights of the API role.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CarShareRepositoryTests
{
	#region Static Instances
	/// <summary>
	/// The moment of the tests.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShareRepositoryTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CarShareRepositoryTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Round Trip Tests
	/// <summary>
	/// Verifies that a share comes back by its owner and its code, and after the join by its member, with every value.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Share_ShouldRoundTripFromCodeToMember()
	{
		var database = await CreateMigratedDatabaseAsync();
		var owner = await SaveAccountAsync(database, 'a');
		var member = await SaveAccountAsync(database, 'b');
		await SaveShareAsync(database, CarShare.Offer(owner, Hash('c'), Now));

		await using (var context = CreateContext(database.OwnerConnectionString))
		{
			var open = (await new CarShareRepository(context).FindByCodeHashAsync(Hash('c')))!;
			open.Id.Should().Be(owner);
			open.CodeExpiresAt.Should().Be(Now.AddMinutes(15));
			open.Join(member, CarShare.RevisionBaseStep * 7, Now).IsSuccess.Should().BeTrue();
			_ = await context.SaveChangesAsync();
		}

		await using var read = CreateContext(database.OwnerConnectionString);
		var repository = new CarShareRepository(read);
		var joined = (await repository.FindByMemberAsync(member))!;
		joined.Id.Should().Be(owner);
		joined.RevisionBase.Should().Be(CarShare.RevisionBaseStep * 7);
		joined.JoinedOn.Should().Be(new DateOnly(2026, 12, 28));
		joined.CodeHash.Should().BeNull();
		(await repository.FindByIdAsync(owner)).Should().BeSameAs(joined);
		(await repository.FindByCodeHashAsync(Hash('c'))).Should().BeNull();
	}

	/// <summary>
	/// Verifies that the read of a participant prefers the car it joined over its own open code, and shows a removal made
	/// elsewhere although the context tracks the share.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadByParticipant_ShouldReadTheDatabaseAndPreferTheMembership()
	{
		var database = await CreateMigratedDatabaseAsync();
		var owner = await SaveAccountAsync(database, 'a');
		var member = await SaveAccountAsync(database, 'b');
		await SaveShareAsync(database, CarShare.Offer(member, Hash('d'), Now));
		await SaveShareAsync(database, Joined(owner, member));

		await using var context = CreateContext(database.OwnerConnectionString);
		var repository = new CarShareRepository(context);
		(await repository.ReadByParticipantAsync(member))!.Id.Should().Be(owner);
		(await repository.ReadByParticipantAsync(owner))!.MemberId.Should().Be(member);
		_ = await repository.FindByIdAsync(owner);
		await ExecuteAsync(database.OwnerConnectionString, $"DELETE FROM car_shares WHERE owner_account_id = '{owner.Value:D}'");

		(await repository.ReadByParticipantAsync(owner)).Should().BeNull();
		context.ChangeTracker.Entries<CarShare>().Should().ContainSingle();
	}
	#endregion

	#region Constraint Tests
	/// <summary>
	/// Verifies that two requests that read the same open code cannot both join.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Join_TwiceWithOneCode_ShouldFailTheSecondSave()
	{
		var database = await CreateMigratedDatabaseAsync();
		var owner = await SaveAccountAsync(database, 'a');
		var first = await SaveAccountAsync(database, 'b');
		var second = await SaveAccountAsync(database, 'c');
		await SaveShareAsync(database, CarShare.Offer(owner, Hash('e'), Now));
		await using var one = CreateContext(database.OwnerConnectionString);
		await using var two = CreateContext(database.OwnerConnectionString);
		(await new CarShareRepository(one).FindByCodeHashAsync(Hash('e')))!.Join(first, CarShare.RevisionBaseStep, Now).IsSuccess.Should().BeTrue();
		(await new CarShareRepository(two).FindByCodeHashAsync(Hash('e')))!.Join(second, CarShare.RevisionBaseStep, Now).IsSuccess.Should().BeTrue();
		_ = await one.SaveChangesAsync();

		var save = async () => await two.SaveChangesAsync().ConfigureAwait(false);

		await save.Should().ThrowAsync<DbUpdateConcurrencyException>();
	}

	/// <summary>
	/// Verifies that an account is the second person of one car only, and that a code opens one share only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_SecondMembershipOrSameCode_ShouldViolateAUniqueIndex()
	{
		var database = await CreateMigratedDatabaseAsync();
		var owner = await SaveAccountAsync(database, 'a');
		var member = await SaveAccountAsync(database, 'b');
		var other = await SaveAccountAsync(database, 'c');
		var third = await SaveAccountAsync(database, 'd');
		await SaveShareAsync(database, Joined(owner, member));
		await SaveShareAsync(database, CarShare.Offer(other, Hash('f'), Now));

		var twoCars = async () => await SaveShareAsync(database, Joined(third, member)).ConfigureAwait(false);
		var sameCode = async () => await SaveShareAsync(database, CarShare.Offer(third, Hash('f'), Now)).ConfigureAwait(false);

		(await twoCars.Should().ThrowAsync<DbUpdateException>()).Which.InnerException.Should().BeOfType<PostgresException>()
			.Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
		(await sameCode.Should().ThrowAsync<DbUpdateException>()).Which.InnerException.Should().BeOfType<PostgresException>()
			.Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
	}

	/// <summary>
	/// Verifies that the database itself refuses an owner as member, a member without a revision base and a hash without an expiry.
	/// </summary>
	/// <param name="columns">The columns beside the owner.</param>
	/// <param name="values">Their values; <c>{0}</c> is the owner and <c>{1}</c> another account.</param>
	/// <param name="constraint">The constraint that refuses them.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("member_account_id, revision_base", "'{0}', 2147483648", "ck_car_shares_member_is_not_owner")]
	[InlineData("member_account_id", "'{1}'", "ck_car_shares_member_with_revision_base")]
	[InlineData("revision_base", "2147483648", "ck_car_shares_member_with_revision_base")]
	[InlineData("code_hash", "'x'", "ck_car_shares_code_with_expiry")]
	[InlineData("code_expires_at", "now()", "ck_car_shares_code_with_expiry")]
	public async Task Insert_BrokenRow_ShouldViolateTheCheckConstraint(string columns, string values, string constraint)
	{
		var database = await CreateMigratedDatabaseAsync();
		var owner = await SaveAccountAsync(database, 'a');
		var other = await SaveAccountAsync(database, 'b');
		var row = string.Format(System.Globalization.CultureInfo.InvariantCulture, values, owner.Value, other.Value);

		var insert = async () => await ExecuteAsync(database.OwnerConnectionString, $"INSERT INTO car_shares (owner_account_id, {columns}) VALUES ('{owner.Value:D}', {row})").ConfigureAwait(false);

		(await insert.Should().ThrowAsync<PostgresException>()).Which.ConstraintName.Should().Be(constraint);
	}
	#endregion

	#region Delete Tests
	/// <summary>
	/// Verifies that the maintenance deletes a share that holds only an expired code, and keeps open codes and shares with a
	/// member.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DeleteExpiredCarShareCodes_ShouldKeepOpenCodesAndMembers()
	{
		var database = await CreateMigratedDatabaseAsync();
		var expired = await SaveAccountAsync(database, 'a');
		var open = await SaveAccountAsync(database, 'b');
		var owner = await SaveAccountAsync(database, 'c');
		var member = await SaveAccountAsync(database, 'd');
		await SaveShareAsync(database, CarShare.Offer(expired, Hash('1'), Now - CarShare.CodeLifetime));
		await SaveShareAsync(database, CarShare.Offer(open, Hash('2'), Now));
		await SaveShareAsync(database, Joined(owner, member));

		await using var context = CreateContext(database.ApiConnectionString);
		var deleted = await new AccountMaintenanceStore(context).DeleteExpiredCarShareCodesAsync(Now, CancellationToken.None);

		deleted.Should().Be(1);
		(await context.Set<CarShare>().Select(share => share.Id).ToListAsync()).Should().BeEquivalentTo([open, owner]);
	}

	/// <summary>
	/// Verifies that deleting the owner or the member ends the sharing and leaves the other account.
	/// </summary>
	/// <param name="deleteOwner">Whether the owner is deleted rather than the member.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Delete_EitherAccount_ShouldCascadeToTheShare(bool deleteOwner)
	{
		var database = await CreateMigratedDatabaseAsync();
		var owner = await SaveAccountAsync(database, 'a');
		var member = await SaveAccountAsync(database, 'b');
		await SaveShareAsync(database, Joined(owner, member));

		await ExecuteAsync(database.OwnerConnectionString, $"DELETE FROM user_accounts WHERE \"Id\" = '{(deleteOwner ? owner : member).Value:D}'");

		await using var read = CreateContext(database.OwnerConnectionString);
		(await read.Set<CarShare>().CountAsync()).Should().Be(0);
		(await read.Set<UserAccount>().CountAsync()).Should().Be(1);
	}
	#endregion

	#region Role Tests
	/// <summary>
	/// Verifies that the API role can select, insert, update and delete in the table.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApiRole_OnTheShareTable_ShouldSelectInsertUpdateAndDelete()
	{
		var database = await CreateMigratedDatabaseAsync();
		var owner = await SaveAccountAsync(database, 'a');
		var statements = new[]
		{
			$"INSERT INTO car_shares (owner_account_id) VALUES ('{owner.Value:D}')",
			"UPDATE car_shares SET joined_on = '2026-12-28'",
			"SELECT count(*) FROM car_shares",
			"DELETE FROM car_shares",
		};

		foreach (var statement in statements)
		{
			var act = async () => await ExecuteAsync(database.ApiConnectionString, statement).ConfigureAwait(false);
			await act.Should().NotThrowAsync($"the API role runs: {statement}");
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the hash of a code.
	/// </summary>
	/// <param name="character">The character the hash repeats.</param>
	/// <returns>The hash.</returns>
	private static ShareCodeHash Hash(char character) => ShareCodeHash.Create(new string(character, 64)).Value;

	/// <summary>
	/// Builds a share that a member joined.
	/// </summary>
	/// <param name="owner">The owner.</param>
	/// <param name="member">The member.</param>
	/// <returns>The share.</returns>
	private static CarShare Joined(UserAccountId owner, UserAccountId member)
	{
		var share = CarShare.Offer(owner, Hash('9'), Now);
		share.Join(member, CarShare.RevisionBaseStep, Now).IsSuccess.Should().BeTrue();
		return share;
	}

	/// <summary>
	/// Makes a database laid out like the server and migrates it as the owner role. The rights of the API role come from the default
	/// privileges of the test server; <c>ServerGrantsTests</c> covers <c>grants.sql</c>.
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
		using var context = CreateContext(database.OwnerConnectionString);
		var account = UserAccount.Create(SubjectHash.Create(new string(subject, 64)).Value, Now);
		await new UserAccountRepository(context).AddAsync(account).ConfigureAwait(false);
		_ = await context.SaveChangesAsync().ConfigureAwait(false);
		return account.Id;
	}

	/// <summary>
	/// Saves a share.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <param name="share">The share.</param>
	/// <returns>A task that completes when the share is saved.</returns>
	private static async Task SaveShareAsync(TestDatabase database, CarShare share)
	{
		using var context = CreateContext(database.OwnerConnectionString);
		await new CarShareRepository(context).AddAsync(share).ConfigureAwait(false);
		_ = await context.SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Runs one statement.
	/// </summary>
	/// <param name="connectionString">The connection string.</param>
	/// <param name="statement">The statement.</param>
	/// <returns>A task that completes when it ran.</returns>
	private static async Task ExecuteAsync(string connectionString, string statement)
	{
		using var connection = new NpgsqlConnection(connectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand(statement, connection);
		_ = await command.ExecuteNonQueryAsync().ConfigureAwait(false);
	}
	#endregion
}
