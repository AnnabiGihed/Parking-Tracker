using ParkingTracker.Backend.Application.Features.Administration.Abstractions;
using ParkingTracker.Backend.Application.Features.Administration.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.GetSourceHealth;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetSourceHealthQuery"/>: groups the fetches of the last days by source and computes the share
///              that got an answer from upstream and the median duration. The median of an even number of fetches is the rounded
///              mean of the two in the middle. A source with no fetch in the period is not listed.
/// </summary>
public sealed class GetSourceHealthQueryHandler : IQueryHandler<GetSourceHealthQuery, IReadOnlyList<SourceHealthEntry>>
{
	#region Fields
	/// <summary>
	/// Reads the fetches.
	/// </summary>
	private readonly IAdminReader reader;

	/// <summary>
	/// The clock the period is counted back from.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetSourceHealthQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the fetches.</param>
	/// <param name="clock">The clock the period is counted back from.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetSourceHealthQueryHandler(IAdminReader reader, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(clock);
		this.reader = reader;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<SourceHealthEntry>>> Handle(GetSourceHealthQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var since = clock.GetUtcNow().UtcDateTime.AddDays(-request.Days);
		var samples = await reader.ListFetchSamplesAsync(since, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<SourceHealthEntry> entries = samples
			.GroupBy(sample => sample.Source)
			.OrderBy(group => group.Key)
			.Select(group => new SourceHealthEntry(
				group.Key,
				group.Count(),
				(double)group.Count(sample => sample.Succeeded) / group.Count(),
				MedianOf(group.Select(sample => sample.DurationMs).Order().ToList())))
			.ToList();
		return Result.Success(entries);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Computes the median of sorted durations.
	/// </summary>
	/// <param name="sorted">The durations, ascending, at least one.</param>
	/// <returns>The middle one, or the rounded mean of the two in the middle.</returns>
	private static int MedianOf(List<int> sorted)
	{
		var middle = sorted.Count / 2;
		return sorted.Count % 2 == 1
			? sorted[middle]
			: (int)Math.Round((sorted[middle - 1] + (double)sorted[middle]) / 2, MidpointRounding.AwayFromZero);
	}
	#endregion
}
