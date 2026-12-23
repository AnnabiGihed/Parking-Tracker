using Hangfire;
using Microsoft.Extensions.Options;
using ParkingTracker.AdminWeb.Features.Authentication;
using ParkingTracker.AdminWeb.Features.Hosting;
using ParkingTracker.ServiceDefaults.Features.Health;
using Pivot.Framework.Infrastructure.Scheduling.Extensions;
using Pivot.Framework.Infrastructure.Scheduling.Options;

namespace ParkingTracker.AdminWeb.Features.Jobs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The Hangfire dashboard at <c>/jobs</c> (ADR-0035), read-only, on the storage registration (ADR-0049) and the dashboard mapping (ADR-0050) of Pivot. It reads the storage the jobs host writes, in the schema
///              <c>hangfire</c>, through a role that can only select: the admin app starts no server, never installs or upgrades the
///              schema (<c>PrepareSchemaIfNecessary</c> is off) and the dashboard refuses every action
///              (Pivot maps it read-only, so there are no buttons, and a posted command is refused). Access follows the policy
///              <c>AdminOnly</c> through the endpoint, not the dashboard's own local-requests filter.
/// </summary>
public static class JobsDashboardExtensions
{
	#region Constants
	/// <summary>
	/// The schema of the Hangfire storage, as the jobs host writes it.
	/// </summary>
	public const string SchemaName = "hangfire";

	/// <summary>
	/// What a Development run without a connection string gets, because Pivot refuses a blank one: the site starts, and the dashboard
	/// and its readiness check report that the storage does not answer. Outside Development the options validator stops the host first.
	/// </summary>
	private const string UnconfiguredConnection = "Host=hangfire-not-configured.invalid";
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the Hangfire storage for reading, the settings of its connection and the readiness check.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration of the host, which Pivot's registration reads.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddJobsDashboard(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);
		_ = services.AddOptions<HangfireStorageOptions>()
			.Configure<IConfiguration>((options, settings) => options.ConnectionString = settings.GetConnectionString(HangfireStorageOptions.ConnectionName))
			.ValidateOnStart();
		_ = services.AddSingleton<IValidateOptions<HangfireStorageOptions>, HangfireStorageOptionsValidator>();
		_ = services.AddPivotHangfire(configuration, options =>
		{
			options.StorageProvider = HangfireStorageProvider.PostgreSql;
			options.ResolveConnectionString = ConnectionStringOf;
			options.ConfigurePostgreSql = static storage =>
			{
				storage.SchemaName = SchemaName;
				storage.PrepareSchemaIfNecessary = false;
				storage.AllowDegradedModeWithoutStorage = false;
			};
			options.ConfigureHangfire = static hangfire => hangfire
				.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
				.UseSimpleAssemblyNameTypeSerializer()
				.UseRecommendedSerializerSettings();
		});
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
		_ = endpoints.MapPivotHangfireDashboard(AdminAuthenticationExtensions.AdminPolicyName, SecurityHeadersMiddleware.JobsPath, static options =>
		{
			options.DashboardTitle = "Parking Tracker jobs (read-only)"; // not-user-text: the Hangfire dashboard is read-only third-party English UI; the title is set once for the process
			options.AppPath = "/";
		});
		return endpoints;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the connection string of the storage when Hangfire starts, so that it comes from the validated options.
	/// </summary>
	/// <param name="provider">The services of the host.</param>
	/// <returns>The configured connection string, or <see cref="UnconfiguredConnection"/>.</returns>
	private static string ConnectionStringOf(IServiceProvider provider)
	{
		var configured = provider.GetRequiredService<IOptions<HangfireStorageOptions>>().Value.ConnectionString;
		return string.IsNullOrWhiteSpace(configured) ? UnconfiguredConnection : configured;
	}
	#endregion
}
