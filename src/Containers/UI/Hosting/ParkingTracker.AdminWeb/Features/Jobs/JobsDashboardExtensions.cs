using Hangfire;
using Hangfire.Dashboard;
using Hangfire.PostgreSql;
using Microsoft.Extensions.Options;
using ParkingTracker.AdminWeb.Features.Authentication;
using ParkingTracker.ServiceDefaults.Features.Health;

namespace ParkingTracker.AdminWeb.Features.Jobs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The Hangfire dashboard at <c>/jobs</c> (ADR-0035), read-only. It reads the storage the jobs host writes, in the schema
///              <c>hangfire</c>, through a role that can only select: the admin app starts no server, never installs or upgrades the
///              schema (<c>PrepareSchemaIfNecessary</c> is off) and the dashboard refuses every action
///              (<c>IsReadOnlyFunc</c> is always true, so there are no buttons, and a posted command is refused). Access follows the policy
///              <c>AdminOnly</c> through the endpoint, not the dashboard's own local-requests filter.
/// </summary>
public static class JobsDashboardExtensions
{
	#region Constants
	/// <summary>
	/// The schema of the Hangfire storage, as the jobs host writes it.
	/// </summary>
	public const string SchemaName = "hangfire";
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the Hangfire storage for reading, the settings of its connection and the readiness check.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddJobsDashboard(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		_ = services.AddOptions<HangfireStorageOptions>()
			.Configure<IConfiguration>((options, configuration) => options.ConnectionString = configuration.GetConnectionString(HangfireStorageOptions.ConnectionName))
			.ValidateOnStart();
		_ = services.AddSingleton<IValidateOptions<HangfireStorageOptions>, HangfireStorageOptionsValidator>();
		_ = services.AddHangfire((provider, configuration) => configuration
			.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
			.UseSimpleAssemblyNameTypeSerializer()
			.UseRecommendedSerializerSettings()
			.UsePostgreSqlStorage(
				bootstrap => bootstrap.UseNpgsqlConnection(provider.GetRequiredService<IOptions<HangfireStorageOptions>>().Value.ConnectionString ?? string.Empty),
				new PostgreSqlStorageOptions { SchemaName = SchemaName, PrepareSchemaIfNecessary = false, AllowDegradedModeWithoutStorage = false }));
		_ = services.AddHealthChecks().AddCheck<HangfireStorageHealthCheck>("hangfire-storage", tags: [HealthEndpoints.ReadyTag]);
		return services;
	}

	/// <summary>
	/// Maps the read-only dashboard at <c>/jobs</c> behind the policy <c>AdminOnly</c>.
	/// </summary>
	/// <param name="endpoints">The endpoint route builder.</param>
	/// <returns>The same endpoint route builder.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is <see langword="null"/>.</exception>
	public static IEndpointRouteBuilder MapJobsDashboard(this IEndpointRouteBuilder endpoints)
	{
		ArgumentNullException.ThrowIfNull(endpoints);
		var storage = endpoints.ServiceProvider.GetRequiredService<JobStorage>();
		var options = new DashboardOptions
		{
			IsReadOnlyFunc = static _ => true,
			DashboardTitle = "Parking Tracker jobs (read-only)", // not-user-text: the Hangfire dashboard is read-only third-party English UI; the title is set once for the process
			AppPath = "/",
			DisplayStorageConnectionString = false,
		};
		_ = endpoints.MapHangfireDashboardWithAuthorizationPolicy(AdminAuthenticationExtensions.AdminPolicyName, "/jobs", options, storage);
		return endpoints;
	}
	#endregion
}
