using Newtonsoft.Json;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Domain.Features.RefreshRuns.Events;
using Pivot.Framework.Domain.DomainEvents;

namespace ParkingTracker.Domain.Tests.Features.CoverageAreas.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests that every domain event of the parking data context survives the outbox's Newtonsoft round trip with its
///              <c>Id</c>, <c>OccurredOnUtc</c> (still UTC) and payload, using the outbox's serialiser settings: a redelivered event
///              must keep its identifier.
/// </summary>
public sealed class ParkingDataEventSerializationTests
{
	#region Static Instances
	/// <summary>
	/// The settings of the Pivot.Framework 2.1.0 outbox publisher and in-process deserialiser.
	/// </summary>
	private static readonly JsonSerializerSettings OutboxSettings = new()
	{
		TypeNameHandling = TypeNameHandling.None,
		ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
		Formatting = Formatting.None,
	};

	/// <summary>
	/// The moment every sample event occurred.
	/// </summary>
	private static readonly DateTime Occurred = new(2026, 12, 1, 2, 30, 0, DateTimeKind.Utc);
	#endregion

	#region Round Trip Tests
	/// <summary>
	/// Verifies that each event deserialises equal to the one serialised, with its identifier and UTC moment.
	/// </summary>
	/// <param name="name">The name of the sample event.</param>
	[Theory]
	[MemberData(nameof(SampleNames))]
	public void RoundTrip_OutboxSettings_ShouldKeepIdAndPayload(string name)
	{
		var original = Samples()[name];

		var restored = (DomainEvent)JsonConvert.DeserializeObject(JsonConvert.SerializeObject(original, OutboxSettings), original.GetType(), OutboxSettings)!;

		restored.Should().Be(original);
		restored.Id.Should().Be(original.Id);
		restored.OccurredOnUtc.Kind.Should().Be(DateTimeKind.Utc);
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Gets the names of the sample events, one theory case each.
	/// </summary>
	/// <returns>The names.</returns>
	public static TheoryData<string> SampleNames() => [.. Samples().Keys];

	/// <summary>
	/// Builds one sample of every event of the parking data context.
	/// </summary>
	/// <returns>The samples by type name.</returns>
	private static Dictionary<string, DomainEvent> Samples()
	{
		var area = Guid.Parse("8d0b8a2e-58f3-4c43-9d55-2d3c86f6a001");
		var snapshot = Guid.Parse("8d0b8a2e-58f3-4c43-9d55-2d3c86f6a002");
		DomainEvent[] samples =
		[
			new CoverageAreaScheduleChangedDomainEvent(NewId(1), Occurred, area, "ixelles", "Daily", "45 3 * * *", true),
			new RefreshRequestedDomainEvent(NewId(2), Occurred, area, "region", "Roadworks"),
			new DatasetPublishedDomainEvent(NewId(3), Occurred, area, "Zones", snapshot, 1200, null),
			new DatasetVerifiedUnchangedDomainEvent(NewId(4), Occurred, area, "Zones", snapshot, Occurred),
			new DatasetRejectedDomainEvent(NewId(5), Occurred, area, "Zones", snapshot, "Refresh.GuardRejected"),
			new OfficialListChangedDomainEvent(NewId(6), Occurred, area, "bruxelles", snapshot),
			new RefreshRunStartedDomainEvent(NewId(7), Occurred, area, "ixelles", "Retry", 2),
			new RefreshRunSucceededDomainEvent(NewId(8), Occurred, area, "ixelles", 1),
			new RefreshRunFailedDomainEvent(NewId(9), Occurred, area, "ixelles", 3, "ParkingBrussels.Timeout"),
		];
		return samples.ToDictionary(sample => sample.GetType().Name, StringComparer.Ordinal);
	}

	/// <summary>
	/// Creates a stable, never empty event identifier.
	/// </summary>
	/// <param name="number">The number that tells the samples apart.</param>
	/// <returns>The identifier.</returns>
	private static Guid NewId(int number) => new($"00000000-0000-4000-8000-{number:D12}");
	#endregion
}
