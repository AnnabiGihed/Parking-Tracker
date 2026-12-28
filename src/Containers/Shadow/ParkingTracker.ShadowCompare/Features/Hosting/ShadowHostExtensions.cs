using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Backend.Application;
using ParkingTracker.Infrastructure;
using ParkingTracker.Infrastructure.PublishedDecisions;
using ParkingTracker.Persistence.EntityFrameworkCore;
using ParkingTracker.ServiceDefaults.Features.Hosting;
using ParkingTracker.ShadowCompare.Features.Engines;
using ParkingTracker.ShadowCompare.Features.Points;
using ParkingTracker.ShadowCompare.Features.Runs;
using Pivot.Framework.Application.Abstractions;

namespace ParkingTracker.ShadowCompare.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The composition of the comparison host, a Generic Host with no HTTP endpoint. It registers the service defaults, the
///              settings, the database context under the read-only <c>pt_shadow</c> role (the connection string comes from configuration
///              or from the secret file the server mounts), the use cases that answer the published-data queries, the phone's upstream
///              source clients and reference data, the committed points, the runner and the scheduler.
/// </summary>
public static class ShadowHostExtensions
{
	#region Constants
	/// <summary>
	/// The folder where the server mounts its secrets, one file per key, named like the configuration key with "__" for ":".
	/// </summary>
	public const string SecretsDirectory = "/run/secrets";

	/// <summary>
	/// The name of the connection string of the parking database.
	/// </summary>
	public const string ConnectionStringName = "ParkingData";
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers everything the comparison host needs.
	/// </summary>
	/// <param name="builder">The host application builder.</param>
	/// <returns>The same builder.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">No connection string is configured, or the points file is invalid.</exception>
	public static HostApplicationBuilder AddShadowCompare(this HostApplicationBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		_ = builder.Configuration.AddKeyPerFile(SecretsDirectory, optional: true);
		_ = builder.AddServiceDefaults();
		var connectionString = builder.Configuration.GetConnectionString(ConnectionStringName);
		if (string.IsNullOrWhiteSpace(connectionString))
		{
			throw new InvalidOperationException(
				$"The connection string '{ConnectionStringName}' is not configured: set ConnectionStrings:{ConnectionStringName} or mount it as a file in {SecretsDirectory}.");
		}

		var services = builder.Services;
		_ = services.AddOptions<ShadowOptions>().Bind(builder.Configuration.GetSection(ShadowOptions.SectionName));
		services.TryAddSingleton(TimeProvider.System);
		_ = services.AddScoped<ICurrentUserProvider, ShadowCurrentUser>();
		_ = services.AddParkingDataPersistence(connectionString);
		_ = services.AddBackendApplication();
		_ = services.AddUpstreamSourceClients();
		_ = services.AddScoped<IReferenceData, PublishedReferenceData>();
		_ = services.AddHttpClient();
		_ = services.AddSingleton(ShadowPointCatalog.LoadSeed());
		_ = services.AddSingleton<IShadowRunner, ShadowRunner>();
		_ = services.AddSingleton<IShadowPing, ShadowDeadManPing>();
		_ = services.AddHostedService<ShadowScheduler>();

		// The use-case assembly also registers the account handlers, whose ports only the API host implements. This host never sends them, so the
		// container check at build time is relaxed for this composition only.
		builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions { ValidateOnBuild = false }));
		return builder;
	}
	#endregion
}
