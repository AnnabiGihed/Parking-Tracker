using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The structural guarantee of ADR-0054: the table of the occupied spaces holds a random number, a position and an end, and
///              nothing that leads to an account. The test names every column, so a new one is a decision and not an accident.
/// </summary>
public sealed class OccupiedSpacePrivacyModelTests
{
	#region Tests
	/// <summary>
	/// Verifies that the table has exactly its three columns and no relation to another table in either direction.
	/// </summary>
	[Fact]
	public void Table_ShouldHoldOnlyAClaimAPositionAndAnEnd()
	{
		var options = new DbContextOptionsBuilder<ParkingDataDbContext>().UseNpgsql("Host=localhost;Database=model-only", npgsql => npgsql.UseNetTopologySuite()).Options;
		using var context = new ParkingDataDbContext(options);
		var table = context.GetService<IDesignTimeModel>().Model.GetEntityTypes().Single(entity => string.Equals(entity.GetTableName(), "occupied_spaces", StringComparison.Ordinal));

		table.GetProperties().Select(property => property.GetColumnName()).Should().BeEquivalentTo("claim_id", "position", "expires_at");
		table.GetForeignKeys().Should().BeEmpty();
		table.GetReferencingForeignKeys().Should().BeEmpty();
	}
	#endregion
}
