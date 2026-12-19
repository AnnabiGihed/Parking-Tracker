using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.Preferences;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="AvailabilityAccountReader"/> on a real PostGIS server (ADR-0045 section 4): consent is off for an account
///              without preferences, on after it is given and off after it is withdrawn, an unknown account is unknown, only opted-in accounts
///              seen in the window are counted, and an erased account leaves no consent behind.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AvailabilityAccountReaderTests
{
	#region Static Instances
	/// <summary>
	/// The day the accounts of the tests were created.
	/// </summary>
	private static readonly DateTimeOffset Start = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityAccountReaderTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AvailabilityAccountReaderTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Contributor Tests
	/// <summary>
	/// Verifies the consent of an account across its life: none, given, withdrawn, and an unknown account.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FindContributor_ShouldFollowTheConsent()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var account = await SaveAccountAsync(connection, 'a', Start);

		(await FindAsync(connection, account)).Should().Be(new AvailabilityContributor(false, new DateOnly(2026, 12, 1)));

		await SetConsentAsync(connection, account, true);
		(await FindAsync(connection, account))!.Shares.Should().BeTrue();

		await SetConsentAsync(connection, account, false);
		(await FindAsync(connection, account))!.Shares.Should().BeFalse();
		(await FindAsync(connection, UserAccountId.New())).Should().BeNull();
	}

	/// <summary>
	/// Verifies that erasing the account removes the consent with it, so nothing about it is left to read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Erasure_ShouldRemoveTheConsent()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var account = await SaveAccountAsync(connection, 'a', Start);
		await SetConsentAsync(connection, account, true);

		using (var context = ParkingDataTestSupport.CreateContext(connection))
		{
			_ = await context.Database.ExecuteSqlAsync($"DELETE FROM user_accounts WHERE \"Id\" = {account.Value}");
		}

		(await FindAsync(connection, account)).Should().BeNull();
		using var read = ParkingDataTestSupport.CreateContext(connection);
		(await new AvailabilityAccountReader(read).CountOptedInSeenSinceAsync(new DateOnly(2020, 1, 1), CancellationToken.None)).Should().Be(0);
	}
	#endregion

	#region Count Tests
	/// <summary>
	/// Verifies that only accounts that consent and were seen on or after the day are counted.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CountOptedInSeenSince_ShouldCountOnlyConsentingAccountsSeenInTheWindow()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var recent = await SaveAccountAsync(connection, 'a', Start.AddDays(10));
		var onTheEdge = await SaveAccountAsync(connection, 'b', Start.AddDays(5));
		var tooOld = await SaveAccountAsync(connection, 'c', Start);
		var notConsenting = await SaveAccountAsync(connection, 'd', Start.AddDays(10));
		var withdrawn = await SaveAccountAsync(connection, 'e', Start.AddDays(10));
		foreach (var account in new[] { recent, onTheEdge, tooOld, withdrawn })
		{
			await SetConsentAsync(connection, account, true);
		}

		await SetConsentAsync(connection, withdrawn, false);
		await SetConsentAsync(connection, notConsenting, false);

		using var context = ParkingDataTestSupport.CreateContext(connection);
		var counted = await new AvailabilityAccountReader(context).CountOptedInSeenSinceAsync(new DateOnly(2026, 12, 6), CancellationToken.None);

		counted.Should().Be(2);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads a contributor through a reader of its own.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <param name="account">The account.</param>
	/// <returns>The contributor, or <see langword="null"/>.</returns>
	private static async Task<AvailabilityContributor?> FindAsync(string connection, UserAccountId account)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await new AvailabilityAccountReader(context).FindContributorAsync(account.Value, CancellationToken.None).ConfigureAwait(false);
	}

	/// <summary>
	/// Saves an account that was created and last seen at a moment.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <param name="subject">The character the subject hash is made of.</param>
	/// <param name="moment">The moment of its creation and last visit.</param>
	/// <returns>The identifier of the account.</returns>
	private static async Task<UserAccountId> SaveAccountAsync(string connection, char subject, DateTimeOffset moment)
	{
		var account = UserAccount.Create(SubjectHash.Create(new string(subject, 64)).Value, moment);

		using var context = ParkingDataTestSupport.CreateContext(connection);
		await new UserAccountRepository(context).AddAsync(account).ConfigureAwait(false);
		_ = await context.SaveChangesAsync().ConfigureAwait(false);
		return account.Id;
	}

	/// <summary>
	/// Gives or withdraws the consent of an account, creating its preferences when needed.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <param name="account">The account.</param>
	/// <param name="share">Whether it consents.</param>
	/// <returns>A task that completes when the preferences are saved.</returns>
	private static async Task SetConsentAsync(string connection, UserAccountId account, bool share)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var repository = new AccountPreferencesRepository(context);
		var preferences = await repository.FindByIdAsync(account).ConfigureAwait(false);
		var day = new DateOnly(2026, 12, 18);
		if (preferences is null)
		{
			preferences = AccountPreferences.CreateEmpty(account, day);
			await repository.AddAsync(preferences).ConfigureAwait(false);
		}

		if (share)
		{
			preferences.GiveAvailabilityConsent("v1", day);
		}
		else
		{
			preferences.WithdrawAvailabilityConsent(day);
		}

		_ = await context.SaveChangesAsync().ConfigureAwait(false);
	}
	#endregion
}
