using System.Globalization;
using System.Text;

namespace ParkingTracker.AdminWeb.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Fills the numbered placeholders of a text read from a resource file, in the language the admin app shows (ADR-0044). The
///              template changes with the language, so it is parsed on each call and never cached in a static field.
/// </summary>
public static class ResourceText
{
	#region Public Methods
	/// <summary>
	/// Fills a template such as <c>Page {0} of {1}</c> with its arguments, formatted in the current culture.
	/// </summary>
	/// <param name="template">The text of the resource, with <c>{0}</c>-style placeholders.</param>
	/// <param name="arguments">The values for the placeholders.</param>
	/// <returns>The filled text.</returns>
	/// <exception cref="FormatException">The template is not a valid composite format.</exception>
	public static string Format(string template, params object?[] arguments)
	{
		return string.Format(CultureInfo.CurrentCulture, CompositeFormat.Parse(template), arguments);
	}
	#endregion
}
