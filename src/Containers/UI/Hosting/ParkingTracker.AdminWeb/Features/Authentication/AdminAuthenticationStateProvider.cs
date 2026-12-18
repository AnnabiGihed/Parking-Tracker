using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using ParkingTracker.AdminWeb.Features.Authentication.Sessions;

namespace ParkingTracker.AdminWeb.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The authentication state of a circuit. A circuit outlives the request that opened it, so the per-request check of the
///              cookie does not reach it; this provider asks the <see cref="IAdminSessionValidator"/> again every five minutes and
///              turns the circuit anonymous when the subject left the allow-list or the session ended, so its pages stop at once.
/// </summary>
public sealed class AdminAuthenticationStateProvider : RevalidatingServerAuthenticationStateProvider
{
	#region Fields
	/// <summary>
	/// Decides whether the principal may still use the app.
	/// </summary>
	private readonly IAdminSessionValidator validator;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminAuthenticationStateProvider"/> class.
	/// </summary>
	/// <param name="loggerFactory">The logger factory.</param>
	/// <param name="validator">Decides whether the principal may still use the app.</param>
	public AdminAuthenticationStateProvider(ILoggerFactory loggerFactory, IAdminSessionValidator validator)
		: base(loggerFactory)
	{
		this.validator = validator;
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(5);

	/// <inheritdoc />
	protected override Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(authenticationState);
		return Task.FromResult(validator.IsValid(authenticationState.User));
	}
	#endregion
}
