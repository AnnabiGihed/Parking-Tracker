using System.Reflection;
using System.Text.Json;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The official documents of the City of Brussels the check fingerprints: the distinct addresses of the sources listed in
///              <c>city-sectors.json</c>, in address order. The file is the phone's own reference file, linked into this assembly, so
///              the phone and the server check the same documents.
/// </summary>
public static class CityDocumentSources
{
	#region Constants
	/// <summary>
	/// The name of the embedded file.
	/// </summary>
	private const string ResourceName = "ParkingTracker.RefreshJobs.Data.city-sectors.json";
	#endregion

	#region Static Instances
	/// <summary>
	/// The addresses, read once.
	/// </summary>
	private static readonly Lazy<IReadOnlyList<string>> Addresses = new(() => Read());
	#endregion

	#region Properties
	/// <summary>
	/// Gets the distinct addresses of the documents, ordered.
	/// </summary>
	public static IReadOnlyList<string> Urls => Addresses.Value;
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the addresses from the embedded file.
	/// </summary>
	/// <returns>The distinct addresses, ordered.</returns>
	/// <exception cref="InvalidOperationException">The file is not embedded or has no source address.</exception>
	private static List<string> Read()
	{
		using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
			?? throw new InvalidOperationException($"The resource '{ResourceName}' is not embedded in the jobs assembly.");
		using var document = JsonDocument.Parse(stream);
		var urls = document.RootElement.EnumerateObject()
			.SelectMany(sector => sector.Value.GetProperty("sources").EnumerateArray())
			.Select(source => source.GetProperty("url").GetString())
			.OfType<string>()
			.Distinct(StringComparer.Ordinal)
			.Order(StringComparer.Ordinal)
			.ToList();
		return urls.Count == 0 ? throw new InvalidOperationException($"The resource '{ResourceName}' lists no document.") : urls;
	}
	#endregion
}
