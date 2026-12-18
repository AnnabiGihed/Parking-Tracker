using Microsoft.Extensions.Options;
using ParkingTracker.AdminWeb.Features.Authentication;

namespace ParkingTracker.AdminWeb.Features.Authentication.AllowList;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The allow-list read once from <see cref="AdminOptions"/> when the app starts, as the API reads it; adding an admin
///              needs a restart of both hosts. Subjects are compared raw and exactly, never trimmed beyond the line they sit on.
/// </summary>
public sealed class AdminAllowList : IAdminAllowList
{
	#region Fields
	/// <summary>
	/// The listed subjects.
	/// </summary>
	private readonly HashSet<string> subjects;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminAllowList"/> class.
	/// </summary>
	/// <param name="options">The admin settings.</param>
	public AdminAllowList(IOptions<AdminOptions> options)
	{
		ArgumentNullException.ThrowIfNull(options);
		subjects = (options.Value.Subjects ?? string.Empty)
			.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
			.ToHashSet(StringComparer.Ordinal);
	}
	#endregion

	#region IAdminAllowList Implementation
	/// <inheritdoc />
	public bool Contains(string? subject)
	{
		return !string.IsNullOrEmpty(subject) && subjects.Contains(subject);
	}
	#endregion
}
