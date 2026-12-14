using Microsoft.Extensions.Options;

namespace ParkingTracker.AdminWeb.Features.Jobs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Refuses to start outside Development without the Hangfire connection string, naming the key and never a value.
/// </summary>
public sealed class HangfireStorageOptionsValidator : IValidateOptions<HangfireStorageOptions>
{
	#region Fields
	/// <summary>
	/// The hosting environment.
	/// </summary>
	private readonly IHostEnvironment environment;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="HangfireStorageOptionsValidator"/> class.
	/// </summary>
	/// <param name="environment">The hosting environment.</param>
	public HangfireStorageOptionsValidator(IHostEnvironment environment)
	{
		this.environment = environment;
	}
	#endregion

	#region IValidateOptions Implementation
	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, HangfireStorageOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		if (environment.IsDevelopment() || !string.IsNullOrWhiteSpace(options.ConnectionString))
		{
			return ValidateOptionsResult.Success;
		}

		return ValidateOptionsResult.Fail(
			$"The connection string 'ConnectionStrings:{HangfireStorageOptions.ConnectionName}' is not configured: mount it as the file ConnectionStrings__{HangfireStorageOptions.ConnectionName} in the secrets folder."); // not-user-text: a configuration error for the operator, written to the log
	}
	#endregion
}
