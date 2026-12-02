using Npgsql;
using ParkingTracker.RefreshJobs.Features.Hosting;

namespace ParkingTracker.RefreshJobs.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="JobsConnectionStrings"/>: the two connection strings have different application names, the
///              Hangfire pool has the configured size, the Entity Framework pool keeps the size of the secret, and the role stays.
/// </summary>
public sealed class JobsConnectionStringsTests
{
	#region Constants
	/// <summary>
	/// A connection string as the server writes it for the jobs role.
	/// </summary>
	private const string Secret = "Host=postgres;Port=5432;Database=parkingdata;Username=pt_jobs;Password=secret;Maximum Pool Size=4";
	#endregion

	#region From Tests
	/// <summary>
	/// Verifies that each connection string has its own application name.
	/// </summary>
	[Fact]
	public void From_ShouldGiveEachStringItsOwnApplicationName()
	{
		var strings = JobsConnectionStrings.From(Secret, 5);

		new NpgsqlConnectionStringBuilder(strings.EntityFramework).ApplicationName.Should().Be(JobsConnectionStrings.EntityFrameworkApplicationName);
		new NpgsqlConnectionStringBuilder(strings.Hangfire).ApplicationName.Should().Be(JobsConnectionStrings.HangfireApplicationName);
	}

	/// <summary>
	/// Verifies that the Hangfire pool has the configured size and the Entity Framework pool keeps the one of the secret.
	/// </summary>
	[Fact]
	public void From_ShouldSizeTheHangfirePoolAndKeepTheEntityFrameworkPool()
	{
		var strings = JobsConnectionStrings.From(Secret, 5);

		new NpgsqlConnectionStringBuilder(strings.Hangfire).MaxPoolSize.Should().Be(5);
		new NpgsqlConnectionStringBuilder(strings.EntityFramework).MaxPoolSize.Should().Be(4);
	}

	/// <summary>
	/// Verifies that both strings keep the role and the database of the secret.
	/// </summary>
	[Fact]
	public void From_ShouldKeepTheRoleAndTheDatabase()
	{
		var strings = JobsConnectionStrings.From(Secret, 5);

		foreach (var text in new[] { strings.EntityFramework, strings.Hangfire })
		{
			var builder = new NpgsqlConnectionStringBuilder(text);
			(builder.Username, builder.Database).Should().Be(("pt_jobs", "parkingdata"));
		}
	}

	/// <summary>
	/// Verifies that a blank connection string is refused.
	/// </summary>
	[Fact]
	public void From_WithABlankConnectionString_ShouldThrow()
	{
		var act = () => JobsConnectionStrings.From(" ", 5);

		act.Should().Throw<ArgumentException>();
	}
	#endregion
}
