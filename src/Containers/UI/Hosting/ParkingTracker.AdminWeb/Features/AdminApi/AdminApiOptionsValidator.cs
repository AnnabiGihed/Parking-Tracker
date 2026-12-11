using Microsoft.Extensions.Options;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Refuses to start outside Development without the address of the API, naming the key and never a value. Development
///              reads its address from the appsettings file of that environment.
/// </summary>
public sealed class AdminApiOptionsValidator : IValidateOptions<AdminApiOptions>
{
	#region Fields
	/// <summary>
	/// The hosting environment.
	/// </summary>
	private readonly IHostEnvironment environment;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminApiOptionsValidator"/> class.
	/// </summary>
	/// <param name="environment">The hosting environment.</param>
	public AdminApiOptionsValidator(IHostEnvironment environment)
	{
		this.environment = environment;
	}
	#endregion

	#region IValidateOptions Implementation
	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, AdminApiOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		if (environment.IsDevelopment())
		{
			return ValidateOptionsResult.Success;
		}

		return Uri.TryCreate(options.BaseAddress, UriKind.Absolute, out _)
			? ValidateOptionsResult.Success
			: ValidateOptionsResult.Fail($"The address of the API '{AdminApiOptions.SectionName}:BaseAddress' is not configured or is not an absolute address."); // not-user-text: a configuration error for the operator, written to the log
	}
	#endregion
}
