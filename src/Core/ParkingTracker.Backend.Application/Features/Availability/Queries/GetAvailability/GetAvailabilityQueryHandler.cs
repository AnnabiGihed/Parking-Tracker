using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.Availability.Services;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetAvailabilityQuery"/> (ADR-0045 section 7): answers from the state held in memory, for the areas the box
///              touches. While the feature is off, the region is not activated or the state is not current, the answer is a success with
///              no enabled area and no available segment, never a failure and never an empty "full": the phone reads it as no signal.
///              The tag is a strong hash of the boundary and of the content, so it changes at a boundary and when the content does.
///              The answer holds no count.
/// </summary>
public sealed class GetAvailabilityQueryHandler : IQueryHandler<GetAvailabilityQuery, AvailabilityAnswer>
{
	#region Fields
	/// <summary>
	/// The kill switch.
	/// </summary>
	private readonly IAvailabilitySettings settings;

	/// <summary>
	/// Holds the published state.
	/// </summary>
	private readonly IPublishedAvailability published;

	/// <summary>
	/// Tells which areas a box touches.
	/// </summary>
	private readonly IPublishedDataReader reader;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetAvailabilityQueryHandler"/> class.
	/// </summary>
	/// <param name="settings">The kill switch.</param>
	/// <param name="published">Holds the published state.</param>
	/// <param name="reader">Tells which areas a box touches.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetAvailabilityQueryHandler(IAvailabilitySettings settings, IPublishedAvailability published, IPublishedDataReader reader, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(published);
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(clock);
		this.settings = settings;
		this.published = published;
		this.reader = reader;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<AvailabilityAnswer>> Handle(GetAvailabilityQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var box = BoundingBoxText.Parse(request.BoundingBox);
		if (box.IsFailure)
		{
			return Result.Failure<AvailabilityAnswer>(box.Error, box.ResultExceptionType);
		}

		var now = clock.GetUtcNow();
		var state = settings.Enabled ? published.Read(now) : null;
		if (state is null || state.AvailableByArea.Count == 0)
		{
			return Answer(AvailabilityBuckets.StartOf(now), [], []);
		}

		var touched = await reader.ReadTouchedAreasAsync(box.Value, cancellationToken).ConfigureAwait(false);
		var areas = touched.Areas.Select(area => area.Value).Where(state.AvailableByArea.ContainsKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
		var available = areas.SelectMany(area => state.AvailableByArea[area]).Order(StringComparer.Ordinal).ToList();
		return Answer(state.AsOf, areas, available);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the answer with its tag.
	/// </summary>
	/// <param name="asOf">The boundary of the state.</param>
	/// <param name="areas">The enabled areas of the box, sorted.</param>
	/// <param name="available">The available segments of those areas, sorted.</param>
	/// <returns>The answer.</returns>
	private static AvailabilityAnswer Answer(DateTimeOffset asOf, IReadOnlyList<string> areas, IReadOnlyList<string> available)
	{
		var text = string.Create(CultureInfo.InvariantCulture, $"{asOf.UtcTicks}|{string.Join(',', areas)}|{string.Join(',', available)}");
		var tag = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
		return new AvailabilityAnswer(asOf, areas, available, $"\"{tag}\"");
	}
	#endregion
}
