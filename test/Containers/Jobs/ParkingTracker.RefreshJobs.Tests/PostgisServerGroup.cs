using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Makes every test class that needs the database share one PostgreSQL container, which takes seconds to start. Every
///              test that starts the host is in this one collection, so the tests run one after the other: Hangfire keeps its
///              configuration and storage in process-wide statics, so two hosts must never run at the same time.
/// </summary>
[CollectionDefinition(Name)]
public sealed class PostgisServerGroup : ICollectionFixture<PostgisServer>
{
	#region Constants
	/// <summary>
	/// The name that test classes put in their <c>Collection</c> attribute.
	/// </summary>
	public const string Name = "postgis";
	#endregion
}
