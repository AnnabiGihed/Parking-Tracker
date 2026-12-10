using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Domain.Features.SavedPlaces.Aggregates;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads and checks the bounding box of a data query (architecture 5.5): four decimal numbers
///              <c>minLon,minLat,maxLon,maxLat</c> in EPSG:4326, with the minimum below the maximum, inside the Brussels box (edges
///              included) and no larger than the limits below. The limits keep a box small; a box that still holds more rows than the
///              cap of its source (<see cref="RowCaps"/>) is refused as <c>box-too-large</c> and asked for in several boxes. The reasons never repeat the box, because a box next to an identity is a location.
/// </summary>
public static class BoundingBoxText
{
	#region Constants
	/// <summary>
	/// The most degrees of latitude a box may span: about 5.5 km.
	/// </summary>
	public const double MaximumLatitudeSpan = 0.05;

	/// <summary>
	/// The most degrees of longitude a box may span: about 5.6 km at the latitude of Brussels.
	/// </summary>
	public const double MaximumLongitudeSpan = 0.08;

	/// <summary>
	/// The slack of the size check, so that a box of exactly the maximum size is accepted despite the rounding of its decimal numbers.
	/// </summary>
	private const double SpanTolerance = 1e-9;

	/// <summary>
	/// The number of values in a box.
	/// </summary>
	private const int ValueCount = 4;
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads a box from its text and checks it against the limits.
	/// </summary>
	/// <param name="text">The text, <c>minLon,minLat,maxLon,maxLat</c>.</param>
	/// <param name="box">The box; the default value when the text is refused.</param>
	/// <param name="problem">Why the text is refused; <see langword="null"/> when it is accepted.</param>
	/// <returns><see langword="true"/> when the box is accepted.</returns>
	public static bool TryParse(string? text, out GeoBox box, [NotNullWhen(false)] out string? problem)
	{
		box = default;
		problem = null;
		if (string.IsNullOrWhiteSpace(text))
		{
			problem = "The bounding box is required: minLon,minLat,maxLon,maxLat in EPSG:4326."; // not-user-text: diagnostic reason of the error, never sent; the answer text is in ErrorTexts
			return false;
		}

		var parts = text.Split(',', StringSplitOptions.TrimEntries);
		if (parts.Length != ValueCount || !TryReadNumbers(parts, out var numbers))
		{
			problem = "The bounding box must be four finite decimal numbers: minLon,minLat,maxLon,maxLat."; // not-user-text: diagnostic reason of the error, never sent; the answer text is in ErrorTexts
			return false;
		}

		var candidate = new GeoBox(South: numbers[1], West: numbers[0], North: numbers[3], East: numbers[2]);
		problem = Check(candidate);
		if (problem is not null)
		{
			return false;
		}

		box = candidate;
		return true;
	}

	/// <summary>
	/// Reads a box and answers a failure for the handler when it is refused; the validator of the query refuses it first, so this only
	/// guards a handler that is called without the validation behavior.
	/// </summary>
	/// <param name="text">The text, <c>minLon,minLat,maxLon,maxLat</c>.</param>
	/// <returns>The box, or a validation failure.</returns>
	public static Result<GeoBox> Parse(string? text)
	{
		return TryParse(text, out var box, out var problem)
			? Result.Success(box)
			: Result.Failure<GeoBox>(PublishedDataErrors.BoundingBoxInvalid(problem), ResultExceptionType.ValidationError);
	}

	/// <summary>
	/// Writes a box in the canonical text the entity tag of an answer is computed from.
	/// </summary>
	/// <param name="box">The box.</param>
	/// <returns>The box as <c>minLon,minLat,maxLon,maxLat</c> with the invariant culture.</returns>
	public static string Format(GeoBox box)
	{
		return string.Create(CultureInfo.InvariantCulture, $"{box.West:R},{box.South:R},{box.East:R},{box.North:R}");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the four numbers of a box.
	/// </summary>
	/// <param name="parts">The four parts of the text.</param>
	/// <param name="numbers">The numbers in the order of the text.</param>
	/// <returns><see langword="true"/> when every part is a finite decimal number.</returns>
	private static bool TryReadNumbers(string[] parts, out double[] numbers)
	{
		numbers = new double[ValueCount];
		for (var index = 0; index < ValueCount; index++)
		{
			if (!double.TryParse(parts[index], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[index]) || !double.IsFinite(numbers[index]))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// Checks the order, the place and the size of a box.
	/// </summary>
	/// <param name="box">The box.</param>
	/// <returns>The reason it is refused, or <see langword="null"/> when it is accepted.</returns>
	private static string? Check(GeoBox box)
	{
		if (box.West >= box.East || box.South >= box.North)
		{
			return "The bounding box must have its minimum below its maximum on both axes."; // not-user-text: diagnostic reason of the error, never sent; the answer text is in ErrorTexts
		}

		var brussels = SavedPlaces.BrusselsBox;
		if (box.West < brussels.West || box.East > brussels.East || box.South < brussels.South || box.North > brussels.North)
		{
			return "The bounding box must lie inside the Brussels region."; // not-user-text: diagnostic reason of the error, never sent; the answer text is in ErrorTexts
		}

		return box.East - box.West > MaximumLongitudeSpan + SpanTolerance || box.North - box.South > MaximumLatitudeSpan + SpanTolerance
			? string.Create(CultureInfo.InvariantCulture, $"The bounding box is too large: at most {MaximumLongitudeSpan} degrees of longitude and {MaximumLatitudeSpan} degrees of latitude.") // not-user-text: diagnostic reason of the error, never sent; the answer text is in ErrorTexts
			: null;
	}
	#endregion
}
