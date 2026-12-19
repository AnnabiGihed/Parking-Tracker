using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailability;
using ParkingTracker.Backend.Application.Features.Availability.Services;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="GetAvailabilityQueryHandler"/> (ADR-0045 section 7): the areas of the box, the empty answer while
///              the feature is off, the region is not activated or the state is stale, a tag that follows the boundary and the content, and an invalid box.
/// </summary>
public sealed class GetAvailabilityQueryHandlerTests
{
	#region Constants
	/// <summary>
	/// The box of the tests.
	/// </summary>
	private const string Box = "4.35,50.82,4.40,50.86";
	#endregion

	#region Fields
	/// <summary>
	/// The clock, in the bucket that starts at 14:30.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 18, 14, 37, 0, TimeSpan.Zero));

	/// <summary>
	/// The settings.
	/// </summary>
	private readonly IAvailabilitySettings settings = Substitute.For<IAvailabilitySettings>();

	/// <summary>
	/// The real state holder.
	/// </summary>
	private readonly PublishedAvailabilityState state = new();

	/// <summary>
	/// Tells the areas of the box.
	/// </summary>
	private readonly IPublishedDataReader reader = Substitute.For<IPublishedDataReader>();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetAvailabilityQueryHandlerTests"/> class: on, a state for two areas, the box touching one.
	/// </summary>
	public GetAvailabilityQueryHandlerTests()
	{
		_ = settings.Enabled.Returns(true);
		_ = reader.ReadTouchedAreasAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(new TouchedAreas(null, [AreaCode.Create("ixelles").Value]));
		state.Publish(new PublishedAvailability(new DateTimeOffset(2026, 12, 18, 14, 30, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 18, 14, 40, 0, TimeSpan.Zero),
			new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["ixelles"] = ["b", "a"], ["uccle"] = ["c"] }));
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that only the areas the box touches are answered, with their segments sorted, and a strong tag.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShouldAnswerTheAreasOfTheBox()
	{
		var result = await Handle(Box);

		result.Value.EnabledAreas.Should().Equal("ixelles");
		result.Value.Available.Should().Equal("a", "b");
		result.Value.AsOf.Should().Be(new DateTimeOffset(2026, 12, 18, 14, 30, 0, TimeSpan.Zero));
		result.Value.EntityTag.Should().MatchRegex("^\"[0-9a-f]{64}\"$");
	}

	/// <summary>
	/// Verifies that the feature being off gives an empty successful answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_FeatureOff_ShouldAnswerEmpty()
	{
		_ = settings.Enabled.Returns(false);

		var result = await Handle(Box);

		result.IsSuccess.Should().BeTrue();
		result.Value.EnabledAreas.Should().BeEmpty();
		result.Value.Available.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a region that is not activated, a state that enables no area, gives an empty successful answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_RegionNotActivated_ShouldAnswerEmpty()
	{
		state.Publish(new PublishedAvailability(new DateTimeOffset(2026, 12, 18, 14, 30, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 18, 14, 40, 0, TimeSpan.Zero), new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)));

		var result = await Handle(Box);

		result.IsSuccess.Should().BeTrue();
		result.Value.EnabledAreas.Should().BeEmpty();
		result.Value.Available.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a state past its boundary gives an empty successful answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_StaleState_ShouldAnswerEmpty()
	{
		clock.Advance(TimeSpan.FromMinutes(10));

		var result = await Handle(Box);

		result.IsSuccess.Should().BeTrue();
		result.Value.EnabledAreas.Should().BeEmpty();
		result.Value.Available.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the tag is the same for the same content and differs when the content or the boundary changes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_Tag_ShouldFollowTheBoundaryAndTheContent()
	{
		var first = (await Handle(Box)).Value.EntityTag;
		var again = (await Handle(Box)).Value.EntityTag;
		state.Publish(new PublishedAvailability(new DateTimeOffset(2026, 12, 18, 14, 30, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 18, 14, 40, 0, TimeSpan.Zero), new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["ixelles"] = ["a"] }));
		var otherContent = (await Handle(Box)).Value.EntityTag;
		state.Publish(new PublishedAvailability(new DateTimeOffset(2026, 12, 18, 14, 40, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 18, 14, 50, 0, TimeSpan.Zero), new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["ixelles"] = ["a"] }));
		clock.Advance(TimeSpan.FromMinutes(5));
		var otherBoundary = (await Handle(Box)).Value.EntityTag;

		again.Should().Be(first);
		otherContent.Should().NotBe(first);
		otherBoundary.Should().NotBe(otherContent);
	}

	/// <summary>
	/// Verifies that a box that is not four numbers is a validation failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_InvalidBox_ShouldBeAValidationFailure()
	{
		var result = await Handle("nope");

		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
	}

	/// <summary>
	/// Verifies that the handler refuses a missing port or clock.
	/// </summary>
	[Fact]
	public void Constructor_MissingArgument_ShouldBeRefused()
	{
		((Func<object>)(() => new GetAvailabilityQueryHandler(null!, state, reader, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new GetAvailabilityQueryHandler(settings, null!, reader, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new GetAvailabilityQueryHandler(settings, state, null!, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new GetAvailabilityQueryHandler(settings, state, reader, null!))).Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sends the query.
	/// </summary>
	/// <param name="box">The box text.</param>
	/// <returns>A task with the result.</returns>
	private Task<Result<AvailabilityAnswer>> Handle(string box)
	{
		return new GetAvailabilityQueryHandler(settings, state, reader, clock).Handle(new GetAvailabilityQuery(box), CancellationToken.None);
	}
	#endregion
}
