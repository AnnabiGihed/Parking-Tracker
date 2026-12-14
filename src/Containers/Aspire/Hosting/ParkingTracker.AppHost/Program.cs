using Aspire.Hosting.ApplicationModel;

namespace ParkingTracker.AppHost;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The local composition of the back end (development only; the server runs the images with Compose, ADR-0023). It
///              describes resources and their order, and holds no secret: PostgreSQL with PostGIS (image postgis/postgis, the line
///              the server runs), the database "parkingdata", a one-shot migration through <c>dotnet ef database update</c> that the
///              API and the jobs host wait for (hosts never migrate), the API with a link to its Scalar reference, and the jobs host
///              (Hangfire, the outbox drain). Locally the connection is the superuser of the container, so the jobs host creates the
///              hangfire schema itself; on the server roles.sql creates it for the role pt_jobs (ADR-0035). The admin web app (S8) is
///              wired to the API (it finds it as "api" through service discovery) and to the database as its Hangfire connection, which
///              reads the dashboard schema the jobs host writes, so it waits for the jobs host. Its Google client ID and secret, and the
///              allow-list, are user secrets of its own project; the API needs the admin client ID in its AdminAudiences. The database
///              password is a generated parameter kept in the user secrets of this project, so the data volume keeps working across restarts.
/// </summary>
public static class Program
{
	#region Constants
	/// <summary>
	/// The connection name the API and the migration read: <c>ConnectionStrings:ParkingData</c>.
	/// </summary>
	private const string ConnectionName = "ParkingData";

	/// <summary>
	/// The connection name the admin web app reads for the Hangfire dashboard: <c>ConnectionStrings:Hangfire</c>.
	/// </summary>
	private const string HangfireConnectionName = "Hangfire";

	/// <summary>
	/// The project that owns the migrations, relative to the repository root.
	/// </summary>
	private const string PersistenceProject = "src/Infrastructure/ParkingTracker.Persistence.EntityFrameworkCore";
	#endregion

	#region Public Methods
	/// <summary>
	/// Describes the resources and runs the application.
	/// </summary>
	/// <param name="args">The command-line arguments.</param>
	public static void Main(string[] args)
	{
		var builder = DistributedApplication.CreateBuilder(args);

		var password = builder.AddParameter(
			"postgres-password",
			new GenerateParameterDefault { MinLength = 24, Special = false },
			secret: true,
			persist: true);
		var postgres = builder.AddPostgres("postgres", password: password)
			.WithImage("postgis/postgis")
			.WithImageTag("17-3.5")
			.WithDataVolume()
			.WithLifetime(ContainerLifetime.Persistent);
		var parkingData = postgres.AddDatabase("parkingdata");

		// The tool manifest lives at the repository root, so the command runs from there.
		var repositoryRoot = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "..", "..", "..", ".."));
		var migrate = builder.AddExecutable(
				"migrate",
				"dotnet",
				repositoryRoot,
				"ef",
				"database",
				"update",
				"--project",
				PersistenceProject)
			.WithReference(parkingData, connectionName: ConnectionName)
			.WaitFor(parkingData);

		var api = builder.AddProject<Projects.ParkingTracker_ApiService>("api")
			.WithReference(parkingData, connectionName: ConnectionName)
			.WaitForCompletion(migrate)
			.WithUrlForEndpoint("https", endpoint => new ResourceUrlAnnotation { Url = "/scalar", DisplayText = "API reference" }); // not-user-text: label of a developer link in the Aspire dashboard, not shown to a driver

		var jobs = builder.AddProject<Projects.ParkingTracker_RefreshJobs>("jobs")
			.WithReference(parkingData, connectionName: ConnectionName)
			.WaitForCompletion(migrate);

		_ = builder.AddProject<Projects.ParkingTracker_AdminWeb>("admin")
			.WithReference(api)
			.WithReference(parkingData, connectionName: HangfireConnectionName)
			.WaitFor(api)
			.WaitFor(jobs);

		_ = builder.AddProject<Projects.ParkingTracker_ShadowCompare>("shadow")
			.WithReference(parkingData, connectionName: ConnectionName)
			.WaitForCompletion(migrate);

		builder.Build().Run();
	}
	#endregion
}
