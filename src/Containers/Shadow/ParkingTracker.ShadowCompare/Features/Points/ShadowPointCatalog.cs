using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace ParkingTracker.ShadowCompare.Features.Points;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Loads and checks the committed points of the comparison. A file that is empty, holds a point outside the Bruxelles box
///              or repeats an identifier is refused at start-up, so a bad edit never reaches the server as a silent gap.
/// </summary>
public static class ShadowPointCatalog
{
	#region Constants
	/// <summary>
	/// The name of the embedded points file.
	/// </summary>
	public const string ResourceName = "ParkingTracker.ShadowCompare.Data.shadow-points.json";

	/// <summary>
	/// The southern edge of the Bruxelles box, in degrees of latitude.
	/// </summary>
	public const double MinimumLatitude = 50.76;

	/// <summary>
	/// The northern edge of the Bruxelles box, in degrees of latitude.
	/// </summary>
	public const double MaximumLatitude = 50.92;

	/// <summary>
	/// The western edge of the Bruxelles box, in degrees of longitude.
	/// </summary>
	public const double MinimumLongitude = 4.24;

	/// <summary>
	/// The eastern edge of the Bruxelles box, in degrees of longitude.
	/// </summary>
	public const double MaximumLongitude = 4.50;
	#endregion

	#region Static Instances
	/// <summary>
	/// The options that read the file.
	/// </summary>
	private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };
	#endregion

	#region Public Methods
	/// <summary>
	/// Loads the points embedded in this assembly.
	/// </summary>
	/// <returns>The valid points, in file order.</returns>
	/// <exception cref="InvalidOperationException">The file is missing or invalid.</exception>
	public static IReadOnlyList<ShadowPoint> LoadEmbedded()
	{
		using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
			?? throw new InvalidOperationException($"The embedded file {ResourceName} is missing.");
		return Parse(stream);
	}

	/// <summary>
	/// Reads and checks a points file.
	/// </summary>
	/// <param name="json">The content of the file.</param>
	/// <returns>The valid points, in file order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The file cannot be read or a point is invalid.</exception>
	public static IReadOnlyList<ShadowPoint> Parse(Stream json)
	{
		ArgumentNullException.ThrowIfNull(json);
		ShadowPointFile? file;
		try
		{
			file = JsonSerializer.Deserialize<ShadowPointFile>(json, ReadOptions);
		}
		catch (JsonException exception)
		{
			throw new InvalidOperationException("The points file is not valid JSON.", exception);
		}

		if (file is null || file.Points.Count == 0)
		{
			throw new InvalidOperationException("The points file holds no point.");
		}

		Validate(file.Points);
		return [.. file.Points];
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Checks every point: an identifier, unique, and coordinates inside the Bruxelles box.
	/// </summary>
	/// <param name="points">The points to check.</param>
	/// <exception cref="InvalidOperationException">A point is invalid.</exception>
	private static void Validate(IEnumerable<ShadowPoint> points)
	{
		var seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (var point in points)
		{
			if (string.IsNullOrWhiteSpace(point.Id) || !seen.Add(point.Id))
			{
				throw new InvalidOperationException($"The point id '{point.Id}' is empty or repeated.");
			}

			var inside = point.Latitude is >= MinimumLatitude and <= MaximumLatitude && point.Longitude is >= MinimumLongitude and <= MaximumLongitude;
			if (!inside)
			{
				throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The point '{point.Id}' ({point.Latitude}, {point.Longitude}) is outside the Bruxelles box."));
			}
		}
	}
	#endregion
}
