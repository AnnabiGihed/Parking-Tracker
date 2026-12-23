using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Queries.GetOccupiedSpaces;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Backend.Application.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="GetOccupiedSpacesQueryHandler"/> (ADR-0054): nothing is read while the feature is switched off, and
///              a box that holds too many spaces is refused instead of cut short.
/// </summary>
public sealed class GetOccupiedSpacesQueryHandlerTests
{
	#region Constants
	/// <summary>
	/// A small box in the Region.
	/// </summary>
	private const string Box = "4.34,50.84,4.36,50.86";
	#endregion

	#region Fields
	/// <summary>
	/// The switch.
	/// </summary>
	private readonly IOccupiedSpaceSettings settings = Substitute.For<IOccupiedSpaceSettings>();

	/// <summary>
	/// The occupied spaces.
	/// </summary>
	private readonly IOccupiedSpaceStore spaces = Substitute.For<IOccupiedSpaceStore>();
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the answer is empty, and the database untouched, while the feature is switched off.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_SwitchedOff_ShouldAnswerNothingWithoutReading()
	{
		var result = await HandleAsync(Box);

		result.Value.Should().BeEmpty();
		_ = await spaces.DidNotReceiveWithAnyArgs().ReadAsync(default!, default, default, default);
	}

	/// <summary>
	/// Verifies that a box that is not a box is refused, also while the feature is switched off.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_BadBox_ShouldFail()
	{
		(await HandleAsync("here")).IsFailure.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the spaces of the box are answered up to the limit, and that one more is a failure.
	/// </summary>
	/// <param name="extra">How many spaces there are above the limit.</param>
	/// <param name="succeeds">Whether the read succeeds.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(0, true)]
	[InlineData(1, false)]
	public async Task Handle_AroundTheLimit_ShouldRefuseTooManySpaces(int extra, bool succeeds)
	{
		_ = settings.Enabled.Returns(true);
		_ = spaces.ReadAsync(Arg.Any<GeoBox>(), Arg.Any<DateTimeOffset>(), RowCaps.Layer + 1, Arg.Any<CancellationToken>())
			.Returns([.. Enumerable.Repeat(new GeoPoint(50.85, 4.35), RowCaps.Layer + extra)]);

		var result = await HandleAsync(Box);

		result.IsSuccess.Should().Be(succeeds);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs the query.
	/// </summary>
	/// <param name="box">The box.</param>
	/// <returns>The answer.</returns>
	private Task<Pivot.Framework.Domain.Shared.Result<IReadOnlyList<GeoPoint>>> HandleAsync(string box)
	{
		return new GetOccupiedSpacesQueryHandler(settings, spaces, new FakeTimeProvider()).Handle(new GetOccupiedSpacesQuery(box), CancellationToken.None);
	}
	#endregion
}
