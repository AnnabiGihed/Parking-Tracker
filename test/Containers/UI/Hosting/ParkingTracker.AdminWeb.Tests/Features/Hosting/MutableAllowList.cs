using ParkingTracker.AdminWeb.Features.Authentication.AllowList;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : An allow-list the tests can change while the host runs, to prove that a removal takes effect on the next request.
/// </summary>
public sealed class MutableAllowList : IAdminAllowList
{
	#region Fields
	/// <summary>
	/// The listed subjects.
	/// </summary>
	private readonly HashSet<string> subjects = new(StringComparer.Ordinal);
	#endregion

	#region IAdminAllowList Implementation
	/// <inheritdoc />
	public bool Contains(string? subject) => subject is not null && subjects.Contains(subject);

	/// <summary>
	/// Adds a subject.
	/// </summary>
	/// <param name="subject">The subject.</param>
	public void Add(string subject) => subjects.Add(subject);

	/// <summary>
	/// Removes a subject.
	/// </summary>
	/// <param name="subject">The subject.</param>
	public void Remove(string subject) => subjects.Remove(subject);
	#endregion
}
