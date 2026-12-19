using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The structural guarantee of ADR-0045 section 2: no table of the data model can tie an account to a street segment or to a
///              time bucket, so no query, backup or leak can say where a driver parked or left. The test reads the model of the context
///              without a database, and fails when any entity gets both an account reference and a segment or bucket column.
/// </summary>
public sealed class AvailabilityPrivacyModelTests
{
	#region Tests
	/// <summary>
	/// Verifies that no entity of the model holds both a reference to an account and a segment key or a bucket.
	/// </summary>
	[Fact]
	public void Model_ShouldNeverHoldAnAccountNextToASegmentOrABucket()
	{
		var offenders = BuildModel().GetEntityTypes()
			.Where(entity => HasAccountReference(entity) && HasSegmentOrBucket(entity))
			.Select(entity => entity.DisplayName())
			.ToList();

		offenders.Should().BeEmpty("an account must never be stored next to a segment or a bucket");
	}

	/// <summary>
	/// Verifies that the check sees what it guards: the counters table is in the model with its segment and bucket, and holds no account.
	/// </summary>
	[Fact]
	public void Model_ShouldHoldTheCountersWithASegmentAndABucketButNoAccount()
	{
		var counters = BuildModel().GetEntityTypes().Single(entity => string.Equals(entity.GetTableName(), "availability_counts", StringComparison.Ordinal));

		HasSegmentOrBucket(counters).Should().BeTrue();
		HasAccountReference(counters).Should().BeFalse();
		BuildModel().GetEntityTypes().Count(HasAccountReference).Should().BeGreaterThan(0, "the accounts tables exist, so the check is not vacuous");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the model of the context without opening a connection.
	/// </summary>
	/// <returns>The model.</returns>
	private static IModel BuildModel()
	{
		var options = new DbContextOptionsBuilder<ParkingDataDbContext>().UseNpgsql("Host=localhost;Database=model-only", npgsql => npgsql.UseNetTopologySuite()).Options;
		using var context = new ParkingDataDbContext(options);
		return context.GetService<IDesignTimeModel>().Model;
	}

	/// <summary>
	/// Tells whether an entity holds the identifier of an account, in a property of that type or named after an account, or a foreign key to one.
	/// </summary>
	/// <param name="entity">The entity.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	private static bool HasAccountReference(IEntityType entity)
	{
		return entity.GetProperties().Any(property => property.ClrType.Equals(typeof(UserAccountId)) || property.Name.Contains("Account", StringComparison.OrdinalIgnoreCase))
			|| entity.GetForeignKeys().Any(key => string.Equals(key.PrincipalEntityType.GetTableName(), "user_accounts", StringComparison.Ordinal))
			|| string.Equals(entity.GetTableName(), "user_accounts", StringComparison.Ordinal);
	}

	/// <summary>
	/// Tells whether an entity holds a segment key or a time bucket.
	/// </summary>
	/// <param name="entity">The entity.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	private static bool HasSegmentOrBucket(IEntityType entity)
	{
		return entity.GetProperties().Any(property => property.Name.Contains("Segment", StringComparison.OrdinalIgnoreCase) || property.Name.Contains("Bucket", StringComparison.OrdinalIgnoreCase));
	}
	#endregion
}
