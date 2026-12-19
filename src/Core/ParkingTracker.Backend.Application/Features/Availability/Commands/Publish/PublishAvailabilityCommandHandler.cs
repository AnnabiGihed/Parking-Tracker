using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Availability.Commands.Publish;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="PublishAvailabilityCommand"/> (ADR-0045 section 3). It holds in memory, until the next boundary, only the
///              segments that meet the thresholds of the last three closed buckets, publishes nothing while the feature is off and enables
///              no area while fewer than 50 opted-in accounts were seen. The segments published are added to the daily totals once per
///              boundary within the process, so a second run for the same boundary adds nothing; a restart inside a boundary may add them once more.
/// </summary>
public sealed class PublishAvailabilityCommandHandler : ICommandHandler<PublishAvailabilityCommand, int>
{
	#region Fields
	/// <summary>
	/// The kill switch.
	/// </summary>
	private readonly IAvailabilitySettings settings;

	/// <summary>
	/// Counts the opted-in accounts that were seen lately.
	/// </summary>
	private readonly IAvailabilityAccountReader accounts;

	/// <summary>
	/// Reads the segments that may be published.
	/// </summary>
	private readonly IAvailabilitySegmentStore segments;

	/// <summary>
	/// Reads the counters and adds to the daily totals.
	/// </summary>
	private readonly IAvailabilityCountStore counts;

	/// <summary>
	/// Holds the published state.
	/// </summary>
	private readonly IPublishedAvailability published;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishAvailabilityCommandHandler"/> class.
	/// </summary>
	/// <param name="settings">The kill switch.</param>
	/// <param name="accounts">Counts the opted-in accounts that were seen lately.</param>
	/// <param name="segments">Reads the segments that may be published.</param>
	/// <param name="counts">Reads the counters and adds to the daily totals.</param>
	/// <param name="published">Holds the published state.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public PublishAvailabilityCommandHandler(
		IAvailabilitySettings settings,
		IAvailabilityAccountReader accounts,
		IAvailabilitySegmentStore segments,
		IAvailabilityCountStore counts,
		IPublishedAvailability published,
		TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(segments);
		ArgumentNullException.ThrowIfNull(counts);
		ArgumentNullException.ThrowIfNull(published);
		ArgumentNullException.ThrowIfNull(clock);
		this.settings = settings;
		this.accounts = accounts;
		this.segments = segments;
		this.counts = counts;
		this.published = published;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<int>> Handle(PublishAvailabilityCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (!settings.Enabled)
		{
			published.Clear();
			return 0;
		}

		var now = clock.GetUtcNow();
		var boundary = AvailabilityBuckets.StartOf(now);
		var activeSince = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-AvailabilityThresholds.ActivityDays);
		var optedIn = await accounts.CountOptedInSeenSinceAsync(activeSince, cancellationToken).ConfigureAwait(false);
		var windowStart = boundary - (AvailabilityThresholds.Bucket * AvailabilityThresholds.WindowBuckets);
		var buckets = await counts.ReadBucketsAsync(windowStart, boundary, cancellationToken).ConfigureAwait(false);
		var publishable = await segments.ReadPublishableAsync(cancellationToken).ConfigureAwait(false);
		var available = AvailabilityEvaluator.Evaluate(buckets, publishable.Select(segment => segment.Key).ToHashSet(StringComparer.Ordinal), boundary, optedIn);
		var activated = optedIn >= AvailabilityThresholds.MinimumOptedInAccounts;
		var byArea = activated ? GroupByArea(publishable, available) : new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
		var alreadyPublished = published.Read(now)?.AsOf == boundary;
		if (available.Count > 0 && !alreadyPublished)
		{
			await counts.AddDailyTotalsAsync(BrusselsTime.At(now).Date, 0, 0, available.Count, cancellationToken).ConfigureAwait(false);
		}

		published.Publish(new PublishedAvailability(boundary, boundary + AvailabilityThresholds.Bucket, byArea));

		return available.Count;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Lists the available segments under each area that has a publishable segment.
	/// </summary>
	/// <param name="publishable">The segments that may be published.</param>
	/// <param name="available">The keys that are available.</param>
	/// <returns>The sorted keys of the available segments by area; an area without one is listed empty.</returns>
	private static Dictionary<string, IReadOnlyList<string>> GroupByArea(IReadOnlyList<PublishableSegment> publishable, IReadOnlySet<string> available)
	{
		return publishable
			.GroupBy(segment => segment.AreaCode, StringComparer.Ordinal)
			.ToDictionary(
				area => area.Key,
				area => (IReadOnlyList<string>)[.. area.Where(segment => available.Contains(segment.Key)).Select(segment => segment.Key).Order(StringComparer.Ordinal)],
				StringComparer.Ordinal);
	}
	#endregion
}
