using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Commands.EnsureCoverageAreas;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.CoverageAreas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="EnsureCoverageAreasCommandHandler"/> with the ports replaced: a missing area is created
///              with the schedules of its seed, an existing one is not added again, a schedule that exists is never overwritten, a
///              missing one is added, and a bad code fails without saving.
/// </summary>
public sealed class EnsureCoverageAreasCommandHandlerTests
{
	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas = Substitute.For<ICoverageAreaRepository>();

	/// <summary>
	/// The unit of work.
	/// </summary>
	private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero));
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="EnsureCoverageAreasCommandHandlerTests"/> class with a unit of work that saves.
	/// </summary>
	public EnsureCoverageAreasCommandHandlerTests()
	{
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));
	}
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that an empty store gets every seeded area with its schedules.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_OnAnEmptyStore_ShouldCreateEveryAreaWithItsSchedules()
	{
		var added = new List<CoverageArea>();
		_ = areas.AddAsync(Arg.Do<CoverageArea>(added.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
		var seeds = new[] { RegionSeed("30 2 * * *"), CitySeed("45 2 * * *") };

		var result = await Handler().Handle(new EnsureCoverageAreasCommand(seeds), CancellationToken.None);

		result.Value.Should().Be(2);
		await areas.Received(2).AddAsync(Arg.Any<CoverageArea>(), Arg.Any<CancellationToken>());
		added.Select(area => area.Code.Value).Should().Equal("region", "bruxelles");
		added[0].Schedules.Should().BeEquivalentTo(seeds[0].Schedules);
		added[1].Schedules.Should().BeEquivalentTo(seeds[1].Schedules);
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a store that only has the region and Bruxelles gets the other municipalities and nothing else.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_OnAStoreWithOnlyTheRegionAndBruxelles_ShouldAddTheOtherMunicipalities()
	{
		var added = new List<CoverageArea>();
		_ = areas.AddAsync(Arg.Do<CoverageArea>(added.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
		var existing = new Dictionary<string, CoverageArea>(StringComparer.Ordinal)
		{
			["region"] = CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value,
			["bruxelles"] = NewCity(new Dictionary<RefreshJob, RefreshSchedule>()),
		};
		_ = areas.FindByCodeAsync(Arg.Any<AreaCode>(), Arg.Any<CancellationToken>())
			.Returns(call => Task.FromResult(existing.GetValueOrDefault(call.Arg<AreaCode>().Value)));
		var municipalities = new[] { ("anderlecht", "50 2 * * *"), ("auderghem", "55 2 * * *"), ("woluwe-pierre", "15 4 * * *") }
			.Select(pair => new CoverageAreaSeed(pair.Item1, AreaKind.Municipality, new Dictionary<RefreshJob, RefreshSchedule> { [RefreshJob.Daily] = Schedule(pair.Item2) }))
			.ToList();
		var seeds = new[] { RegionSeed("30 2 * * *"), CitySeed("45 2 * * *") }.Concat(municipalities).ToList();

		var result = await Handler().Handle(new EnsureCoverageAreasCommand(seeds), CancellationToken.None);

		result.Value.Should().Be(3);
		added.Select(area => area.Code.Value).Should().Equal("anderlecht", "auderghem", "woluwe-pierre");
		added.Should().OnlyContain(area => area.Kind == AreaKind.Municipality && area.Schedules.Count == 1 && area.Schedules.ContainsKey(RefreshJob.Daily));
	}

	/// <summary>
	/// Verifies that an area that exists is not added again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAnExistingArea_ShouldNotAddItAgain()
	{
		var seed = CitySeed("45 2 * * *");
		StubExisting(NewCity(seed.Schedules));

		var result = await Handler().Handle(new EnsureCoverageAreasCommand([seed]), CancellationToken.None);

		result.Value.Should().Be(0);
		await areas.DidNotReceive().AddAsync(Arg.Any<CoverageArea>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a schedule that was changed since the area was seeded is kept.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAChangedSchedule_ShouldKeepIt()
	{
		var existing = NewCity(new Dictionary<RefreshJob, RefreshSchedule> { [RefreshJob.Daily] = Schedule("0 4 * * *") });
		StubExisting(existing);

		_ = await Handler().Handle(new EnsureCoverageAreasCommand([CitySeed("45 2 * * *")]), CancellationToken.None);

		existing.Schedules[RefreshJob.Daily].CronExpression.Should().Be("0 4 * * *");
	}

	/// <summary>
	/// Verifies that a job without a schedule gets its default and the others are left alone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAMissingSchedule_ShouldAddOnlyThatOne()
	{
		var existing = NewCity(new Dictionary<RefreshJob, RefreshSchedule> { [RefreshJob.Daily] = Schedule("0 4 * * *") });
		StubExisting(existing);

		_ = await Handler().Handle(new EnsureCoverageAreasCommand([CitySeed("45 2 * * *")]), CancellationToken.None);

		existing.Schedules[RefreshJob.Daily].CronExpression.Should().Be("0 4 * * *");
		existing.Schedules[RefreshJob.CityDocuments].CronExpression.Should().Be("20 */6 * * *");
	}

	/// <summary>
	/// Verifies that a seed with a code that is not valid fails and nothing is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAnInvalidCode_ShouldFailWithoutSaving()
	{
		var seed = new CoverageAreaSeed("Not A Code!", AreaKind.Municipality, new Dictionary<RefreshJob, RefreshSchedule>());

		var result = await Handler().Handle(new EnsureCoverageAreasCommand([seed]), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the handler under test.
	/// </summary>
	/// <returns>The handler.</returns>
	private EnsureCoverageAreasCommandHandler Handler() => new(areas, unitOfWork, clock);

	/// <summary>
	/// Makes the repository find one existing area, whatever the code.
	/// </summary>
	/// <param name="area">The area to find.</param>
	private void StubExisting(CoverageArea area)
	{
		_ = areas.FindByCodeAsync(Arg.Any<AreaCode>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<CoverageArea?>(area));
	}

	/// <summary>
	/// Builds an enabled schedule.
	/// </summary>
	/// <param name="cron">The cron expression.</param>
	/// <returns>The schedule.</returns>
	private static RefreshSchedule Schedule(string cron) => RefreshSchedule.Create(cron, enabled: true).Value;

	/// <summary>
	/// Builds the seed of the region.
	/// </summary>
	/// <param name="daily">The daily cron.</param>
	/// <returns>The seed.</returns>
	private static CoverageAreaSeed RegionSeed(string daily) => new(
		"region",
		AreaKind.Region,
		new Dictionary<RefreshJob, RefreshSchedule> { [RefreshJob.Daily] = Schedule(daily), [RefreshJob.Roadworks] = Schedule("10 * * * *") });

	/// <summary>
	/// Builds the seed of the City of Brussels.
	/// </summary>
	/// <param name="daily">The daily cron.</param>
	/// <returns>The seed.</returns>
	private static CoverageAreaSeed CitySeed(string daily) => new(
		"bruxelles",
		AreaKind.Municipality,
		new Dictionary<RefreshJob, RefreshSchedule> { [RefreshJob.Daily] = Schedule(daily), [RefreshJob.CityDocuments] = Schedule("20 */6 * * *") });

	/// <summary>
	/// Builds the City of Brussels with some schedules.
	/// </summary>
	/// <param name="schedules">The schedules to set.</param>
	/// <returns>The area.</returns>
	private CoverageArea NewCity(IReadOnlyDictionary<RefreshJob, RefreshSchedule> schedules)
	{
		var area = CoverageArea.Create(AreaCode.Create("bruxelles").Value, AreaKind.Municipality).Value;
		foreach (var (job, schedule) in schedules)
		{
			_ = area.ChangeSchedule(job, schedule, clock.GetUtcNow());
		}

		return area;
	}
	#endregion
}
