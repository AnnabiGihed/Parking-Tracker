using Microsoft.Extensions.Options;

namespace ParkingTracker.ApiService.Features.Authentication.GoogleSignIn;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Refuses to start outside Development when the Google settings point anywhere but Google: the metadata address and
///              the issuers must be Google, at least one audience must be configured, the admin audiences
///              must be real identifiers and no identifier may be both a phone and an admin audience (ADR-0038). A test issuer is therefore possible only
///              in Development and in tests, never in a deployed environment (ADR-0025).
/// </summary>
public sealed class GoogleAuthenticationOptionsValidator : IValidateOptions<GoogleAuthenticationOptions>
{
	#region Fields
	/// <summary>
	/// The hosting environment.
	/// </summary>
	private readonly IHostEnvironment environment;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GoogleAuthenticationOptionsValidator"/> class.
	/// </summary>
	/// <param name="environment">The hosting environment.</param>
	public GoogleAuthenticationOptionsValidator(IHostEnvironment environment)
	{
		this.environment = environment;
	}
	#endregion

	#region IValidateOptions Implementation
	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, GoogleAuthenticationOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		if (environment.IsDevelopment())
		{
			return ValidateOptionsResult.Success;
		}

		var failures = new List<string>();
		if (!string.Equals(options.MetadataAddress, GoogleAuthenticationOptions.GoogleMetadataAddress, StringComparison.Ordinal))
		{
			failures.Add($"{GoogleAuthenticationOptions.SectionName}:MetadataAddress must be the metadata address of Google outside Development."); // not-user-text: start-up configuration error for the operator, never shown to a user
		}

		var expectedIssuers = new[] { GoogleAuthenticationOptions.GoogleIssuer, GoogleAuthenticationOptions.GoogleIssuerWithScheme };
		if (!options.ValidIssuers.Order(StringComparer.Ordinal).SequenceEqual(expectedIssuers.Order(StringComparer.Ordinal), StringComparer.Ordinal))
		{
			failures.Add($"{GoogleAuthenticationOptions.SectionName}:ValidIssuers must be the issuers of Google outside Development."); // not-user-text: start-up configuration error for the operator, never shown to a user
		}

		if (!options.Audiences.Any(audience => !string.IsNullOrWhiteSpace(audience)))
		{
			failures.Add($"{GoogleAuthenticationOptions.SectionName}:Audiences needs at least one client identifier outside Development."); // not-user-text: start-up configuration error for the operator, never shown to a user
		}

		failures.AddRange(AdminAudienceFailures(options));
		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Checks the admin audiences: none may be blank, and none may also be an audience of the phone, because the admin role would then
	/// be reachable from the phone client.
	/// </summary>
	/// <param name="options">The settings.</param>
	/// <returns>The failure messages; empty when the admin audiences are fine.</returns>
	private static IEnumerable<string> AdminAudienceFailures(GoogleAuthenticationOptions options)
	{
		if (options.AdminAudiences.Any(string.IsNullOrWhiteSpace))
		{
			yield return $"{GoogleAuthenticationOptions.SectionName}:AdminAudiences must not hold a blank client identifier."; // not-user-text: start-up configuration error for the operator, never shown to a user
		}

		var phone = options.Audiences.Where(audience => !string.IsNullOrWhiteSpace(audience)).ToHashSet(StringComparer.Ordinal);
		if (options.AdminAudiences.Any(audience => !string.IsNullOrWhiteSpace(audience) && phone.Contains(audience)))
		{
			yield return $"{GoogleAuthenticationOptions.SectionName}:AdminAudiences must not repeat a client identifier of Audiences."; // not-user-text: start-up configuration error for the operator, never shown to a user
		}
	}
	#endregion
}
