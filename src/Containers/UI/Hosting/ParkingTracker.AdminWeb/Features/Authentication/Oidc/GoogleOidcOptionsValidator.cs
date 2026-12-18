using Microsoft.Extensions.Options;

namespace ParkingTracker.AdminWeb.Features.Authentication.Oidc;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Refuses to start outside Development without the client ID and the client secret of the Google Web client. The message
///              names the missing key and never a value.
/// </summary>
public sealed class GoogleOidcOptionsValidator : IValidateOptions<GoogleOidcOptions>
{
	#region Fields
	/// <summary>
	/// The hosting environment.
	/// </summary>
	private readonly IHostEnvironment environment;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GoogleOidcOptionsValidator"/> class.
	/// </summary>
	/// <param name="environment">The hosting environment.</param>
	public GoogleOidcOptionsValidator(IHostEnvironment environment)
	{
		this.environment = environment;
	}
	#endregion

	#region IValidateOptions Implementation
	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, GoogleOidcOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		if (environment.IsDevelopment())
		{
			return ValidateOptionsResult.Success;
		}

		var failures = new List<string>();
		if (string.IsNullOrWhiteSpace(options.ClientId))
		{
			failures.Add($"The Google client ID '{GoogleOidcOptions.SectionName}:ClientId' is not configured: mount it as the file Authentication__Google__ClientId in the secrets folder."); // not-user-text: a configuration error for the operator, written to the log
		}

		if (string.IsNullOrWhiteSpace(options.ClientSecret))
		{
			failures.Add($"The Google client secret '{GoogleOidcOptions.SectionName}:ClientSecret' is not configured: mount it as the file Authentication__Google__ClientSecret in the secrets folder."); // not-user-text: a configuration error for the operator, written to the log
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
	#endregion
}
