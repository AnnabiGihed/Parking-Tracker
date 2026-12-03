using Hangfire;
using Hangfire.PostgreSql;

namespace ParkingTracker.RefreshJobs.Features.Scheduling;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the Hangfire storage and serializer on PostgreSQL (ADR-0013, ADR-0035), outside Pivot scheduling package.
///              The storage lives in the schema <c>hangfire</c>, which the role of the host owns: the host installs and upgrades
///              its tables at start-up, and a storage that cannot be installed stops the host instead of starting it without
///              jobs. The sliding invisibility timeout keeps a long refresh from being fetched a second time.
/// </summary>
public static class HangfireRegistration
{
	#region Constants
	/// <summary>
	/// The schema of the Hangfire storage.
	/// </summary>
	public const string SchemaName = "hangfire";
	#endregion

	#region Static Instances
	/// <summary>
	/// How long Hangfire keeps the history of a finished job (architecture 5.6).
	/// </summary>
	private static readonly TimeSpan JobHistory = TimeSpan.FromDays(30);
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the Hangfire storage and serializer, without a server.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="connectionString">The connection string of the Hangfire storage.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="connectionString"/> is <see langword="null"/> or blank.</exception>
	public static IServiceCollection AddParkingHangfire(this IServiceCollection services, string connectionString)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
		var storage = new PostgreSqlStorageOptions
		{
			SchemaName = SchemaName,
			PrepareSchemaIfNecessary = true,
			AllowDegradedModeWithoutStorage = false,
			UseSlidingInvisibilityTimeout = true,
		};
		_ = services.AddHangfire((_, configuration) => configuration
			.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
			.UseSimpleAssemblyNameTypeSerializer()
			.UseRecommendedSerializerSettings()
			.UsePostgreSqlStorage(bootstrap => bootstrap.UseNpgsqlConnection(connectionString), storage)
			.WithJobExpirationTimeout(JobHistory));
		return services;
	}
	#endregion
}
