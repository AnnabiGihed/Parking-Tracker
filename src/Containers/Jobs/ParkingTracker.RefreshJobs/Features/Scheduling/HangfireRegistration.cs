using Hangfire;
using Pivot.Framework.Infrastructure.Scheduling.Extensions;
using Pivot.Framework.Infrastructure.Scheduling.Options;

namespace ParkingTracker.RefreshJobs.Features.Scheduling;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the Hangfire storage and serializer on PostgreSQL through Pivot's scheduling package (ADR-0049, ADR-0035).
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
	/// <param name="configuration">The configuration of the host, which Pivot's registration reads.</param>
	/// <param name="connectionString">The connection string of the Hangfire storage.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="connectionString"/> is <see langword="null"/> or blank.</exception>
	public static IServiceCollection AddParkingHangfire(this IServiceCollection services, IConfiguration configuration, string connectionString)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);
		ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
		return services.AddPivotHangfire(configuration, options =>
		{
			options.StorageProvider = HangfireStorageProvider.PostgreSql;
			options.ResolveConnectionString = _ => connectionString;
			options.ConfigurePostgreSql = static storage =>
			{
				storage.SchemaName = SchemaName;
				storage.PrepareSchemaIfNecessary = true;
				storage.AllowDegradedModeWithoutStorage = false;
				storage.UseSlidingInvisibilityTimeout = true;
			};
			options.ConfigureHangfire = ConfigureSerializerAndHistory;
		});
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sets the serializer the admin app reads the jobs with, and how long the history is kept.
	/// </summary>
	/// <param name="hangfire">The Hangfire configuration, after Pivot selected the storage.</param>
	private static void ConfigureSerializerAndHistory(IGlobalConfiguration hangfire)
	{
		_ = hangfire
			.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
			.UseSimpleAssemblyNameTypeSerializer()
			.UseRecommendedSerializerSettings();

		// Pivot hands over the configuration without its storage, and WithJobExpirationTimeout needs the storage; selecting the storage made it the current one.
		JobStorage.Current.JobExpirationTimeout = JobHistory;
	}
	#endregion
}
