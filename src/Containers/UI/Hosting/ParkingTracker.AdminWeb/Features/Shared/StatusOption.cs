using System.Globalization;
using ParkingTracker.AdminWeb.Resources;

namespace ParkingTracker.AdminWeb.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One entry of a status filter: the status code the API filters on, which never changes with the language, and the label
///              the admin reads, which is the status word in the language of the app (ADR-0044).
/// </summary>
/// <param name="Value">The status code, as the API sends and accepts it.</param>
/// <param name="Label">The status in the language of the app, or the code when the status has no text.</param>
public sealed record StatusOption(string Value, string Label)
{
	#region Public Methods
	/// <summary>
	/// Builds the entries of a filter for some status codes, labelled in the current UI language.
	/// </summary>
	/// <param name="statuses">The status codes.</param>
	/// <returns>The entries, in the order of the codes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="statuses"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<StatusOption> For(IEnumerable<string> statuses)
	{
		ArgumentNullException.ThrowIfNull(statuses);
		return statuses.Select(status => new StatusOption(status, StatusTexts.ResourceManager.GetString(status, CultureInfo.CurrentUICulture) ?? status)).ToList();
	}
	#endregion
}
