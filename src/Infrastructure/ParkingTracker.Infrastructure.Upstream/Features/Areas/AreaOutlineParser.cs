using System.Text.Json;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Parsing;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Upstream.Features.Areas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the UrbIS <c>bm_urbis:urbadm_mu</c> answer into the outlines of the municipalities. The outlines decide which
///              areas a box answer needs, so nothing is dropped silently: a feature whose national code is not one of the 19
///              municipalities, or that has no polygon, makes the whole answer a bad response.
/// </summary>
public static class AreaOutlineParser
{
	#region Constants
	/// <summary>
	/// The name of this data in failure messages.
	/// </summary>
	public const string What = "municipality outlines"; // not-user-text: name of the source data in failure messages, logged and never shown
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the answer of the municipality outlines request.
	/// </summary>
	/// <param name="json">Response body of the municipality outlines request.</param>
	/// <returns>The outlines, or an <c>Urbis.BadResponse</c> failure.</returns>
	public static Result<IReadOnlyList<AreaOutline>> Parse(string json)
	{
		var read = GeoJson.ReadFeatures(json, UpstreamService.Urbis, What, FeatureFilter.All, features => ToOutlines(features));
		return read.IsFailure ? Result.Failure<IReadOnlyList<AreaOutline>>(read.Error, read.ResultExceptionType) : read.Value;
	}

	/// <summary>
	/// Checks that a whole download holds every municipality exactly once. A missing municipality would make a box over it touch
	/// no area and be answered with no rows instead of being refused, so an incomplete set is a bad response.
	/// </summary>
	/// <param name="outlines">The outlines of every page of the download.</param>
	/// <returns>A success, or an <c>Urbis.BadResponse</c> failure.</returns>
	public static Result CheckComplete(IReadOnlyCollection<AreaOutline> outlines)
	{
		ArgumentNullException.ThrowIfNull(outlines);
		var distinct = outlines.Select(outline => outline.Area).Distinct().Count();
		return outlines.Count == AreaCode.MunicipalityCount && distinct == AreaCode.MunicipalityCount
			? Result.Success()
			: Result.Failure(SourceFailures.BadResponse(UpstreamService.Urbis, What));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Converts the features into outlines, stopping at the first feature that cannot be one.
	/// </summary>
	/// <param name="features">The GeoJSON feature objects.</param>
	/// <returns>The outlines, or the bad response failure.</returns>
	private static Result<IReadOnlyList<AreaOutline>> ToOutlines(IReadOnlyList<JsonElement> features)
	{
		var outlines = new List<AreaOutline>(features.Count);
		foreach (var feature in features)
		{
			var outline = ToOutline(feature);
			if (outline is null)
			{
				return Result.Failure<IReadOnlyList<AreaOutline>>(SourceFailures.BadResponse(UpstreamService.Urbis, What));
			}

			outlines.Add(outline);
		}

		return outlines;
	}

	/// <summary>
	/// Converts a feature into an outline.
	/// </summary>
	/// <param name="feature">The GeoJSON feature object.</param>
	/// <returns>The outline, or <see langword="null"/> when the national code is unknown or the feature has no polygon.</returns>
	private static AreaOutline? ToOutline(JsonElement feature)
	{
		var properties = GeoJson.Properties(feature);
		var nationalCode = JsonValues.TextOrNumber(properties, "national_code");
		var area = AreaCode.FromNationalCode(nationalCode);
		var shape = GeoJson.ReadShape(feature);
		if (area.IsFailure || shape.Polygons.Count == 0)
		{
			return null;
		}

		return new AreaOutline(
			area.Value,
			nationalCode!,
			JsonValues.Text(properties, "name_fr") ?? string.Empty,
			JsonValues.Text(properties, "name_nl") ?? string.Empty,
			shape);
	}
	#endregion
}
