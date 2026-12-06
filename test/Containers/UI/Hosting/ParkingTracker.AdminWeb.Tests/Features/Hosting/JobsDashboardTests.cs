using System.Net;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.AdminWeb.Features.Hosting;
using ParkingTracker.Persistence.EntityFrameworkCore;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Host tests of the dashboard at /jobs against a real PostgreSQL storage that holds one waiting job: it refuses a visitor
///              who is not signed in, shows an admin the pages without any action button, refuses a posted command and leaves the job
///              where it was, and carries the policy of its own that allows the inline script of the dashboard and nothing else more
///              than the app does. The readiness check answers 200 when the storage answers. One test runs the dashboard as the read-only
///              database role of the server, under the rights of <c>grants.sql</c>, so a right the pages need and the role lacks fails here.
/// </summary>
[Collection(AdminHostGroup.Name)]
public sealed class JobsDashboardTests
{
	#region Fields
	/// <summary>
	/// The shared PostgreSQL container.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="JobsDashboardTests"/> class.
	/// </summary>
	/// <param name="server">The shared PostgreSQL container.</param>
	public JobsDashboardTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Creates a database whose <c>hangfire</c> schema the way the jobs host would install it, with one job waiting.
	/// </summary>
	/// <returns>The connection string, the identifier of the waiting job and the storage that holds it.</returns>
	private async Task<(string ConnectionString, string JobId, JobStorage Storage)> PrepareStorageAsync()
	{
		var database = await server.CreateEmptyDatabaseAsync().ConfigureAwait(false);
		var (jobId, storage) = InstallStorage(database.AdminConnectionString);
		return (database.AdminConnectionString, jobId, storage);
	}

	/// <summary>
	/// Creates a database laid out like the server under the policy of <c>roles.sql</c> and <c>grants.sql</c>, installs the
	/// <c>hangfire</c> schema as the jobs role (the owner of the schema, as the jobs host does) and queues one job and one recurring job.
	/// </summary>
	/// <returns>The connection string of the read-only role of the dashboard.</returns>
	private async Task<string> PrepareStorageForTheReadOnlyRoleAsync()
	{
		var database = await server.CreateDatabaseWithRolesAsync().ConfigureAwait(false);
		var options = new DbContextOptionsBuilder<ParkingDataDbContext>()
			.UseNpgsql(database.OwnerConnectionString, npgsql => npgsql.UseNetTopologySuite())
			.Options;
		using (var context = new ParkingDataDbContext(options))
		{
			await context.Database.MigrateAsync().ConfigureAwait(false);
		}

		var roles = await File.ReadAllTextAsync("roles.sql").ConfigureAwait(false);
		var grants = await File.ReadAllTextAsync("grants.sql").ConfigureAwait(false);
		await server.ApplyServerPolicyAsync(database, roles, grants).ConfigureAwait(false);
		_ = InstallStorage(database.JobsConnectionString);
		return server.ConnectAsAdminHangfire(database);
	}

	/// <summary>
	/// Installs the <c>hangfire</c> schema through a connection and queues one job and one recurring job.
	/// </summary>
	/// <param name="connectionString">The connection string of the role that installs the schema.</param>
	/// <returns>The identifier of the waiting job and the storage that holds it.</returns>
	private static (string JobId, JobStorage Storage) InstallStorage(string connectionString)
	{
		// A host of an earlier test left its disposed logger factory as the process-wide Hangfire log provider.
		Hangfire.Logging.LogProvider.SetCurrentLogProvider(null);
		var services = new ServiceCollection();
		_ = services.AddHangfire(configuration => configuration
			.UsePostgreSqlStorage(
				bootstrap => bootstrap.UseNpgsqlConnection(connectionString),
				new PostgreSqlStorageOptions { SchemaName = "hangfire", PrepareSchemaIfNecessary = true }));

		// Not disposed: Hangfire keeps the logger factory of this provider in static state shared by every test.
		var provider = services.BuildServiceProvider();
		var storage = provider.GetRequiredService<JobStorage>();
		var jobId = new BackgroundJobClient(storage).Enqueue(() => Console.Out.WriteLine("waiting"));
		new RecurringJobManager(storage).AddOrUpdate("refresh:test", () => Console.Out.WriteLine("recurring"), "0 3 * * *");
		return (jobId, storage);
	}
	#endregion

	#region Access Tests
	/// <summary>
	/// Verifies that a visitor who is not signed in is sent to Google, never shown the dashboard.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Anonymous_ShouldNotShowTheDashboard()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();

		using var response = await client.GetAsync(new Uri("/jobs", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.Found);
		response.Headers.Location!.Host.Should().Be("accounts.google.com");
	}

	/// <summary>
	/// Verifies that the data endpoints of the dashboard answer a visitor who is not signed in with a redirect, never with data.
	/// </summary>
	/// <param name="path">The path of the endpoint.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("/jobs/stats")]
	[InlineData("/jobs/jobs/enqueued")]
	public async Task Get_AnonymousDataEndpoint_ShouldNotAnswerOk(string path)
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();

		using var response = await client.GetAsync(new Uri(path, UriKind.Relative));

		response.StatusCode.Should().NotBe(HttpStatusCode.OK);
		response.StatusCode.Should().Be(HttpStatusCode.Found);
	}

	/// <summary>
	/// Verifies that an account that was removed from the allow-list loses the dashboard with the rest.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_AccountRemovedFromTheAllowList_ShouldNotShowTheDashboard()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);
		factory.AllowList.Remove(AdminWebFactory.AdminSubject);

		using var response = await client.GetAsync(new Uri("/jobs", UriKind.Relative));

		response.StatusCode.Should().NotBe(HttpStatusCode.OK);
	}
	#endregion

	#region Read-only Tests
	/// <summary>
	/// Verifies that an admin sees the dashboard and its job list with no action button and with the dashboard's own policy, and that
	/// the readiness check passes on the same storage.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Admin_ShouldShowTheDashboardWithoutActionButtons()
	{
		var (connectionString, _, _) = await PrepareStorageAsync();
		using var factory = new AdminWebFactory(settings: new Dictionary<string, string?>(StringComparer.Ordinal) { ["ConnectionStrings:Hangfire"] = connectionString });
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		using var home = await client.GetAsync(new Uri("/jobs", UriKind.Relative));
		using var enqueued = await client.GetAsync(new Uri("/jobs/jobs/enqueued", UriKind.Relative));
		using var ready = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

		home.StatusCode.Should().Be(HttpStatusCode.OK);
		home.Headers.GetValues("Content-Security-Policy").Single().Should().Be(SecurityHeadersMiddleware.JobsDashboardPolicy);
		enqueued.StatusCode.Should().Be(HttpStatusCode.OK);
		var html = await enqueued.Content.ReadAsStringAsync();
		html.Should().Contain("Hangfire").And.Contain("waiting");
		html.Should().NotContain("js-jobs-list-command").And.NotContain("js-jobs-list-checkbox");
		ready.StatusCode.Should().Be(HttpStatusCode.OK);
	}

	/// <summary>
	/// Verifies that the dashboard shows its pages through the read-only database role of the server, which has no right
	/// but the <c>SELECT</c> of <c>grants.sql</c> on the <c>hangfire</c> schema.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_AdminThroughTheReadOnlyDatabaseRole_ShouldShowTheDashboardPages()
	{
		var connectionString = await PrepareStorageForTheReadOnlyRoleAsync();
		using var factory = new AdminWebFactory(settings: new Dictionary<string, string?>(StringComparer.Ordinal) { ["ConnectionStrings:Hangfire"] = connectionString });
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		foreach (var path in new[] { "/jobs", "/jobs/jobs/enqueued", "/jobs/recurring" })
		{
			using var response = await client.GetAsync(new Uri(path, UriKind.Relative));

			response.StatusCode.Should().Be(HttpStatusCode.OK, path);
		}
	}

	/// <summary>
	/// Verifies that a command posted to the dashboard is refused and the job it named is still waiting.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Post_DeleteCommand_ShouldBeRefusedAndLeaveTheJob()
	{
		var (connectionString, jobId, storage) = await PrepareStorageAsync();
		using var factory = new AdminWebFactory(settings: new Dictionary<string, string?>(StringComparer.Ordinal) { ["ConnectionStrings:Hangfire"] = connectionString });
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		using var response = await client.PostAsync(new Uri($"/jobs/jobs/actions/delete/{jobId}", UriKind.Relative), new FormUrlEncodedContent([]));

		response.IsSuccessStatusCode.Should().BeFalse();
		var details = storage.GetMonitoringApi().JobDetails(jobId);
		details.History.Should().NotContain(entry => string.Equals(entry.StateName, "Deleted", StringComparison.Ordinal));
	}
	#endregion
}
