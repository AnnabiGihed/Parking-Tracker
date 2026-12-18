using Microsoft.Extensions.Options;
using ParkingTracker.ApiService.Features.Authentication.GoogleSignIn;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.ApiService.Features.Authentication.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Decides at sign-in whether a session is an admin session (ADR-0038): the subject is on the <see cref="AdminAllowList"/>
///              and the audience of the Google ID token is one of <see cref="GoogleAuthenticationOptions.AdminAudiences"/>. A phone
///              sign-in of an admin therefore stays an ordinary session. The audiences are compared exactly, and an empty list makes
///              no session an admin session.
/// </summary>
public sealed class AdminSessionPolicy : IAdminSessionPolicy
{
	#region Fields
	/// <summary>
	/// The admin allow-list.
	/// </summary>
	private readonly AdminAllowList admins;

	/// <summary>
	/// The client identifiers of the admin web app.
	/// </summary>
	private readonly HashSet<string> adminAudiences;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminSessionPolicy"/> class.
	/// </summary>
	/// <param name="admins">The admin allow-list.</param>
	/// <param name="options">The Google settings with the admin audiences.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AdminSessionPolicy(AdminAllowList admins, IOptions<GoogleAuthenticationOptions> options)
	{
		ArgumentNullException.ThrowIfNull(admins);
		ArgumentNullException.ThrowIfNull(options);
		this.admins = admins;
		adminAudiences = options.Value.AdminAudiences.Where(audience => !string.IsNullOrWhiteSpace(audience)).ToHashSet(StringComparer.Ordinal);
	}
	#endregion

	#region IAdminSessionPolicy Implementation
	/// <inheritdoc />
	public bool IsAdminSession(SubjectHash subjectHash, string audience)
	{
		ArgumentNullException.ThrowIfNull(subjectHash);
		ArgumentNullException.ThrowIfNull(audience);
		return adminAudiences.Contains(audience) && admins.Contains(subjectHash);
	}
	#endregion
}
