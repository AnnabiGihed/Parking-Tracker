using Npgsql;

namespace ParkingTracker.RefreshJobs.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The two connection strings the jobs host derives from the one secret it is given (ADR-0035): one for Entity
///              Framework and one for Hangfire. Each has its own pool and its own application name, so the two show apart in
///              <c>pg_stat_activity</c> and neither can use the connections of the other. The role stays the one in the secret.
/// </summary>
/// <param name="EntityFramework">The connection string of the database context; its pool size is the one of the secret.</param>
/// <param name="Hangfire">The connection string of the Hangfire storage.</param>
public sealed record JobsConnectionStrings(string EntityFramework, string Hangfire)
{
	#region Constants
	/// <summary>
	/// The application name of the database context.
	/// </summary>
	public const string EntityFrameworkApplicationName = "parking-tracker-jobs";

	/// <summary>
	/// The application name of the Hangfire storage.
	/// </summary>
	public const string HangfireApplicationName = "parking-tracker-hangfire";
	#endregion

	#region Factory Methods
	/// <summary>
	/// Derives the two connection strings.
	/// </summary>
	/// <param name="connectionString">The connection string of the secret.</param>
	/// <param name="hangfirePoolSize">The maximum pool size of the Hangfire connections.</param>
	/// <returns>The two connection strings.</returns>
	/// <exception cref="ArgumentException"><paramref name="connectionString"/> is blank or not a PostgreSQL connection string.</exception>
	public static JobsConnectionStrings From(string connectionString, int hangfirePoolSize)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
		var entityFramework = new NpgsqlConnectionStringBuilder(connectionString) { ApplicationName = EntityFrameworkApplicationName };
		var hangfire = new NpgsqlConnectionStringBuilder(connectionString)
		{
			ApplicationName = HangfireApplicationName,
			MaxPoolSize = hangfirePoolSize,
		};
		return new JobsConnectionStrings(entityFramework.ConnectionString, hangfire.ConnectionString);
	}
	#endregion
}
