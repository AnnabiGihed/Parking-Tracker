using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ParkingTracker.AdminWeb.Features.Jobs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The readiness check of the admin app: it opens the Hangfire connection and runs <c>SELECT 1</c>, which the read-only
///              role may do. It answers unhealthy without the error text, because the readiness endpoint publishes only a status.
/// </summary>
public sealed class HangfireStorageHealthCheck : IHealthCheck
{
	#region Fields
	/// <summary>
	/// The storage settings.
	/// </summary>
	private readonly IOptions<HangfireStorageOptions> options;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="HangfireStorageHealthCheck"/> class.
	/// </summary>
	/// <param name="options">The storage settings.</param>
	public HangfireStorageHealthCheck(IOptions<HangfireStorageOptions> options)
	{
		this.options = options;
	}
	#endregion

	#region IHealthCheck Implementation
	/// <inheritdoc />
	public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		var connectionString = options.Value.ConnectionString;
		if (string.IsNullOrWhiteSpace(connectionString))
		{
			return HealthCheckResult.Unhealthy("No Hangfire connection string."); // not-user-text: the description of a health check, read by the operator
		}

		try
		{
			var connection = new NpgsqlConnection(connectionString);
			await using (connection.ConfigureAwait(false))
			{
				await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
				var command = new NpgsqlCommand("SELECT 1", connection);
				await using (command.ConfigureAwait(false))
				{
					_ = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				}
			}

			return HealthCheckResult.Healthy();
		}
		catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException or TimeoutException)
		{
			return HealthCheckResult.Unhealthy("The Hangfire storage does not answer."); // not-user-text: the description of a health check, read by the operator
		}
	}
	#endregion
}
