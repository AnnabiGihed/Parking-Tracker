using NSubstitute;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.SpotCheck;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="ParkingTracker.ViewModels.Features.SpotCheck.SpotDetailsViewModel"/> and
///              <see cref="ParkingTracker.ViewModels.Features.MapLayers.LayersSheetViewModel"/>: the details open only on an answer, close
///              when the answer is being replaced, and the layers sheet opens and closes.
/// </summary>
public sealed class SpotDetailsViewModelTests
{
	#region Test Infrastructure
	/// <summary>
	/// Gives the spot check a free answer at a pin.
	/// </summary>
	/// <param name="ui">The fixture.</param>
	/// <returns>A task that completes when the answer is shown.</returns>
	private static async Task ShowAnAnswerAsync(UiFixture ui)
	{
		var surface = new ZoneSurface("1", "Avenue Louise", "Louizalaan", "IXELLES", 1, null, new SurfaceShape([]));
		var decision = SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.SectorListUnavailable), new ZoneReading(surface, null, null));
		ui.Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(decision));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here).ConfigureAwait(false);
	}
	#endregion

	#region Details Tests
	/// <summary>
	/// Verifies that the details do not open while the banner holds no answer.
	/// </summary>
	[Fact]
	public void Open_WithoutAnAnswer_ShouldStayClosed()
	{
		using var ui = new UiFixture();
		var details = new ParkingTracker.ViewModels.Features.SpotCheck.SpotDetailsViewModel(ui.Spot);

		details.Open().Should().BeFalse();

		details.IsOpen.Should().BeFalse();
		details.CanOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the details open on an answer and show it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_WithAnAnswer_ShouldOpenAndShowTheStatus()
	{
		using var ui = new UiFixture();
		var details = new ParkingTracker.ViewModels.Features.SpotCheck.SpotDetailsViewModel(ui.Spot);
		await ShowAnAnswerAsync(ui);

		details.Open().Should().BeTrue();

		details.IsOpen.Should().BeTrue();
		details.Status.Title.Should().Be("Free with your card");
		details.Chips.Should().NotBeEmpty();
	}

	/// <summary>
	/// Verifies that the details close when a new check replaces the answer, so that the old answer is not kept on screen.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_WhenANewCheckStarts_ShouldClose()
	{
		using var ui = new UiFixture();
		var details = new ParkingTracker.ViewModels.Features.SpotCheck.SpotDetailsViewModel(ui.Spot);
		await ShowAnAnswerAsync(ui);
		details.Open();
		var pending = new TaskCompletionSource<Result<SpotDecision>>();
		ui.Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(_ => pending.Task);

		var check = ui.Spot.HandleMapClickAsync(new GeoPoint(50.83, 4.36));

		details.IsOpen.Should().BeFalse();
		pending.SetResult(Result.Success(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable))));
		await check;
	}
	#endregion

	#region Layers Sheet Tests
	/// <summary>
	/// Verifies that the layers sheet opens and closes and tells the screen.
	/// </summary>
	[Fact]
	public void LayersSheet_OpenAndClose_ShouldChangeIsOpenAndRaiseChanged()
	{
		var sheet = new ParkingTracker.ViewModels.Features.MapLayers.LayersSheetViewModel();
		var changes = 0;
		sheet.Changed += (_, _) => changes++;

		sheet.Open();
		sheet.IsOpen.Should().BeTrue();
		sheet.Close();

		sheet.IsOpen.Should().BeFalse();
		changes.Should().Be(2);
	}
	#endregion
}
