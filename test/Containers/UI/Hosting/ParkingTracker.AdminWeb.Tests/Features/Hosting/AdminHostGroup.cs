using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Makes every test class that starts the admin host share one PostgreSQL container and run one after the other:
///              Hangfire keeps its configuration in process-wide statics, so two hosts must not start at the same time.
/// </summary>
[CollectionDefinition(Name)]
public sealed class AdminHostGroup : ICollectionFixture<PostgisServer>
{
	#region Constants
	/// <summary>
	/// The name that test classes put in their <c>Collection</c> attribute.
	/// </summary>
	public const string Name = "admin-host";
	#endregion
}
