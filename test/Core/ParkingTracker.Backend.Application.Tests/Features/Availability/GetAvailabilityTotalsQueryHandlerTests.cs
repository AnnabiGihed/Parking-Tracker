using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailabilityTotals;
using ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;
using ParkingTracker.Domain.Features.Availability.Services;

namespace ParkingTracker.Backend.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="GetAvailabilityTotalsQueryHandler"/> (ADR-0045 section 3): the first day read is counted back from
///              the Brussels date, today included, so the window follows the Brussels midnight and the clock changes, not the UTC day; and the
///              default period is the number of days the totals are kept, on the server and in the admin contract alike.
/// </summary>
public sealed class GetAvailabilityTotalsQueryHandlerTests
{
	#region Window Tests
	/// <summary>
	/// Verifies that the first day read is the Brussels date minus the days asked plus one, around the Brussels midnight in winter and in summer.
	/// </summary>
	/// <param name="now">The clock in UTC.</param>
	/// <param name="days">The days asked.</param>
	/// <param name="firstDay">The first Brussels day expected.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("2026-12-18T12:00:00+00:00", 1, "2026-12-18")]
	[InlineData("2026-12-18T23:30:00+00:00", 1, "2026-12-19")]
	[InlineData("2026-12-18T23:30:00+00:00", 30, "2026-11-20")]
	[InlineData("2026-06-30T21:59:00+00:00", 7, "2026-06-24")]
	[InlineData("2026-06-30T22:00:00+00:00", 7, "2026-06-25")]
	public async Task Handle_ShouldCountTheWindowBackFromTheBrusselsDate(string now, int days, string firstDay)
	{
		var counts = Substitute.For<IAvailabilityCountStore>();
		var clock = new FakeTimeProvider(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture));

		_ = await new GetAvailabilityTotalsQueryHandler(counts, clock).Handle(new GetAvailabilityTotalsQuery(days), CancellationToken.None);

		await counts.Received(1).ReadDailyTotalsAsync(DateOnly.Parse(firstDay, CultureInfo.InvariantCulture), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the totals of the store come back as they are, newest first.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShouldReturnTheTotalsOfTheStore()
	{
		var totals = new[] { new DailyTotal(new DateOnly(2026, 12, 18), 5, 3, 2), new DailyTotal(new DateOnly(2026, 12, 17), 1, 0, 0) };
		var counts = Substitute.For<IAvailabilityCountStore>();
		_ = counts.ReadDailyTotalsAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(totals);

		var result = await new GetAvailabilityTotalsQueryHandler(counts, new FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero)))
			.Handle(new GetAvailabilityTotalsQuery(), CancellationToken.None);

		result.Value.Should().Equal(totals);
	}

	/// <summary>
	/// Verifies that the handler refuses a missing store or clock.
	/// </summary>
	[Fact]
	public void Constructor_MissingArgument_ShouldBeRefused()
	{
		((Func<object>)(() => new GetAvailabilityTotalsQueryHandler(null!, TimeProvider.System))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new GetAvailabilityTotalsQueryHandler(Substitute.For<IAvailabilityCountStore>(), null!))).Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Retention Tests
	/// <summary>
	/// Verifies that the default period, the longest period and the retention of the domain and of the admin contract are one number.
	/// </summary>
	[Fact]
	public void DefaultDays_ShouldBeTheRetentionOfTheTotals()
	{
		new GetAvailabilityTotalsQuery().Days.Should().Be(AvailabilityThresholds.TotalsRetentionDays);
		GetAvailabilityTotalsQueryValidator.MaximumDays.Should().Be(AvailabilityThresholds.TotalsRetentionDays);
		AvailabilityTotalsResponse.RetentionDays.Should().Be(AvailabilityThresholds.TotalsRetentionDays);
	}
	#endregion
}
