using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Domain.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Improves the position of a stop the detector found. One fix scatters by several metres, so the slow fixes taken just
///              after the car stopped are combined into a weighted median, which a single outlier barely moves. It never decides
///              whether or when a parking is reported: it only changes the position and accuracy of the fix that is about to be returned.
/// </summary>
public static class StopPositionEstimator
{
	#region Constants
	/// <summary>
	/// Speed in metres per second below which a fix counts as taken at rest; a fix without a speed counts too.
	/// </summary>
	public const double SlowSpeed = 1;

	/// <summary>
	/// The fewest fixes of one rest from which an estimate is made.
	/// </summary>
	public const int MinimumFixes = 3;

	/// <summary>
	/// Distance in metres from the first slow fix at which the phone has left the stop, so that later fixes are not used.
	/// </summary>
	public const double StopRadiusMetres = 15;

	/// <summary>
	/// The largest distance in metres between the estimate and the detected position; farther away the fixes describe another place.
	/// </summary>
	public const double MaximumShiftMetres = 15;

	/// <summary>
	/// The accuracy in metres below which a fix gets no extra weight, which also guards the weight against an accuracy of zero or less.
	/// </summary>
	private const double MinimumWeightedAccuracyMetres = 1;
	#endregion

	#region Static Instances
	/// <summary>
	/// How long after the first fix of a rest its fixes are used.
	/// </summary>
	public static readonly TimeSpan RestLength = TimeSpan.FromSeconds(60);
	#endregion

	#region Public Methods
	/// <summary>
	/// Estimates where the car stopped from the slow fixes after <paramref name="start"/>, up to the first fix more than
	/// <see cref="StopRadiusMetres"/> from the first slow one. A faster fix separates two rests, for example waiting next to a space
	/// and standing in it. When it is known when the user started walking, the last rest before that is taken for the parked car;
	/// otherwise the first, because a later one may be the user standing somewhere else. Only rests of at least
	/// <see cref="MinimumFixes"/> fixes count.
	/// </summary>
	/// <param name="history">The good fixes, oldest first.</param>
	/// <param name="detected">The fix the detector found.</param>
	/// <param name="start">The moment after which fixes belong to the stop.</param>
	/// <param name="walkEnter">When the user started walking, or <see langword="null"/>; used only when it is after <paramref name="start"/>.</param>
	/// <returns>
	/// <paramref name="detected"/> with the weighted median position and the median accuracy of the fixes used, or
	/// <paramref name="detected"/> unchanged when no rest has <see cref="MinimumFixes"/> fixes or the median lies more than
	/// <see cref="MaximumShiftMetres"/> from it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="history"/> or <paramref name="detected"/> is <see langword="null"/>.</exception>
	public static GpsFix Estimate(IReadOnlyList<GpsFix> history, GpsFix detected, DateTimeOffset start, DateTimeOffset? walkEnter)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentNullException.ThrowIfNull(detected);
		var walked = walkEnter > start ? walkEnter : null;
		var rests = SplitIntoRests(history.Where(fix => fix.Time > start && !(fix.Time >= walked)));
		var fixes = walked is null ? rests.Find(HasEnoughFixes) : rests.FindLast(HasEnoughFixes);
		if (fixes is null)
		{
			return detected;
		}

		var point = new GeoPoint(WeightedMedian(fixes, fix => fix.Point.Latitude), WeightedMedian(fixes, fix => fix.Point.Longitude));
		return GeoMath.Distance(point, detected.Point) > MaximumShiftMetres
			? detected
			: detected with { Point = point, AccuracyMetres = Median(fixes.Select(fix => fix.AccuracyMetres)) };
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Groups the slow fixes into rests, until the phone has left the stop.
	/// </summary>
	/// <param name="fixes">The fixes that may belong to the stop, oldest first.</param>
	/// <returns>The slow fixes of each rest, the earliest rest first.</returns>
	private static List<List<GpsFix>> SplitIntoRests(IEnumerable<GpsFix> fixes)
	{
		var rests = new List<List<GpsFix>>();
		var isMoving = true;
		foreach (var fix in fixes)
		{
			if (rests.Count > 0 && GeoMath.Distance(fix.Point, rests[0][0].Point) > StopRadiusMetres)
			{
				break;
			}

			if (!IsSlow(fix))
			{
				isMoving = true;
			}
			else if (isMoving)
			{
				rests.Add([fix]);
				isMoving = false;
			}
			else if (fix.Time - rests[^1][0].Time <= RestLength)
			{
				rests[^1].Add(fix);
			}
		}

		return rests;
	}

	/// <summary>
	/// Tells whether a rest has enough fixes for an estimate.
	/// </summary>
	/// <param name="rest">The slow fixes of the rest.</param>
	/// <returns><see langword="true"/> when there are at least <see cref="MinimumFixes"/>.</returns>
	private static bool HasEnoughFixes(List<GpsFix> rest) => rest.Count >= MinimumFixes;

	/// <summary>
	/// Tells whether a fix was taken while the phone hardly moved.
	/// </summary>
	/// <param name="fix">The fix.</param>
	/// <returns><see langword="true"/> when the fix has no speed or one below <see cref="SlowSpeed"/>.</returns>
	private static bool IsSlow(GpsFix fix) => fix.SpeedMetresPerSecond is not { } speed || speed < SlowSpeed;

	/// <summary>
	/// Gives the value at which half of the total weight is reached, each fix weighing the inverse square of its accuracy.
	/// </summary>
	/// <param name="fixes">At least one fix.</param>
	/// <param name="value">The coordinate to take the median of.</param>
	/// <returns>The weighted median.</returns>
	private static double WeightedMedian(List<GpsFix> fixes, Func<GpsFix, double> value)
	{
		var weighted = fixes.Select(fix => (Value: value(fix), Weight: WeightOf(fix))).OrderBy(item => item.Value).ToList();
		var half = weighted.Sum(item => item.Weight) / 2;
		var reached = 0d;
		foreach (var item in weighted)
		{
			reached += item.Weight;
			if (reached >= half)
			{
				return item.Value;
			}
		}

		return weighted[^1].Value;
	}

	/// <summary>
	/// Gives the weight of a fix.
	/// </summary>
	/// <param name="fix">The fix.</param>
	/// <returns>One over the square of the accuracy.</returns>
	private static double WeightOf(GpsFix fix)
	{
		var accuracy = Math.Max(fix.AccuracyMetres, MinimumWeightedAccuracyMetres);
		return 1 / (accuracy * accuracy);
	}

	/// <summary>
	/// Gives the plain median, the mean of the two middle values for an even count.
	/// </summary>
	/// <param name="values">At least one value.</param>
	/// <returns>The median.</returns>
	private static double Median(IEnumerable<double> values)
	{
		var sorted = values.Order().ToList();
		var middle = sorted.Count / 2;
		return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
	}
	#endregion
}
