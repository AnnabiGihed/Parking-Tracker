using ParkingTracker.Domain.Features.MapLayers.ValueObjects;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.MapLayers;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="LayerRules"/>: the zoom level from which each layer shows, the zone image when zoomed out,
///              and the house-number detail from zoom 16.
/// </summary>
public sealed class LayerRulesTests
{
	#region Static Instances
	/// <summary>
	/// Every layer switched on.
	/// </summary>
	private static readonly LayerSettings AllOn = new(true, true, true, true, true);

	/// <summary>
	/// The padded area of a load.
	/// </summary>
	private static readonly MapBounds Box = new(50.80, 4.30, 50.84, 4.34);

	/// <summary>
	/// A view inside <see cref="Box"/>.
	/// </summary>
	private static readonly MapBounds Inner = new(50.81, 4.31, 50.83, 4.33);

	/// <summary>
	/// The time of the load.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
	#endregion

	#region Zoom Tests
	/// <summary>
	/// Verifies the zoom level at which each layer starts to show.
	/// </summary>
	/// <param name="zoom">The zoom level.</param>
	/// <param name="streets">Whether the street layer shows.</param>
	/// <param name="spaces">Whether the parking spaces show.</param>
	/// <param name="works">Whether the roadworks show.</param>
	/// <param name="carParks">Whether the car parks show.</param>
	/// <param name="chargers">Whether the charging points show.</param>
	[Theory]
	[InlineData(13, false, false, false, false, false)]
	[InlineData(14, false, false, false, true, false)]
	[InlineData(15, true, false, true, true, true)]
	[InlineData(16, true, false, true, true, true)]
	[InlineData(17, true, true, true, true, true)]
	public void ActiveAt_Zoom_ShouldShowEachLayerFromItsMinimum(double zoom, bool streets, bool spaces, bool works, bool carParks, bool chargers)
	{
		LayerRules.ActiveAt(AllOn, zoom).Should().Be(new LayerSettings(streets, spaces, works, carParks, chargers));
	}

	/// <summary>
	/// Verifies that a layer that is switched off stays off at any zoom.
	/// </summary>
	[Fact]
	public void ActiveAt_SwitchedOff_ShouldStayOff()
	{
		LayerRules.ActiveAt(new LayerSettings(false, false, false, false, false), 19).Should().Be(new LayerSettings(false, false, false, false, false));
	}

	/// <summary>
	/// Verifies that the zone image shows only zoomed out with the street layer on.
	/// </summary>
	[Fact]
	public void ShowsZoneImage_Cases_ShouldShowOnlyZoomedOutWithStreetsOn()
	{
		LayerRules.ShowsZoneImage(AllOn, 14).Should().BeTrue();
		LayerRules.ShowsZoneImage(AllOn, 15).Should().BeFalse();
		LayerRules.ShowsZoneImage(new LayerSettings(false), 10).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that house numbers are fetched from zoom 16.
	/// </summary>
	[Fact]
	public void NeedsHouseNumbers_Zoom_ShouldStartAtSixteen()
	{
		LayerRules.NeedsHouseNumbers(15).Should().BeFalse();
		LayerRules.NeedsHouseNumbers(16).Should().BeTrue();
	}
	#endregion

	#region Reload Tests
	/// <summary>
	/// Verifies that the first view always loads.
	/// </summary>
	[Fact]
	public void IsReloadNeeded_NothingLoaded_ShouldBeTrue()
	{
		LayerRules.IsReloadNeeded(null, Inner, AllOn, 17, Now).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a view inside the loaded area with the same layers and a recent load does not reload.
	/// </summary>
	[Fact]
	public void IsReloadNeeded_InsideLoadedAreaAndFresh_ShouldBeFalse()
	{
		LayerRules.IsReloadNeeded(LoadedAt17(Now), Inner, AllOn, 17, Now.AddSeconds(30)).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a view that leaves the loaded area reloads.
	/// </summary>
	[Fact]
	public void IsReloadNeeded_OutsideLoadedArea_ShouldBeTrue()
	{
		var moved = new MapBounds(50.84, 4.35, 50.86, 4.37);

		LayerRules.IsReloadNeeded(LoadedAt17(Now), moved, AllOn, 17, Now).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a change of the active layers reloads, even inside the loaded area.
	/// </summary>
	[Fact]
	public void IsReloadNeeded_ActiveLayersChanged_ShouldBeTrue()
	{
		LayerRules.IsReloadNeeded(LoadedAt17(Now), Inner, AllOn, 16, Now).Should().BeTrue();
		LayerRules.IsReloadNeeded(LoadedAt17(Now), Inner, AllOn with { Works = false }, 17, Now).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that crossing the house-number zoom reloads.
	/// </summary>
	[Fact]
	public void IsReloadNeeded_HouseNumberNeedChanged_ShouldBeTrue()
	{
		var loaded = new LoadedArea(Box, LayerRules.ActiveAt(AllOn, 17), HouseNumbers: false, Now);

		LayerRules.IsReloadNeeded(loaded, Inner, AllOn, 17, Now).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a load as old as the refresh interval is repeated.
	/// </summary>
	[Fact]
	public void IsReloadNeeded_LoadIsOld_ShouldBeTrue()
	{
		LayerRules.IsReloadNeeded(LoadedAt17(Now), Inner, AllOn, 17, Now + LayerRules.RefreshInterval).Should().BeTrue();
	}
	#endregion

	#region Helpers
	/// <summary>
	/// Describes a load at zoom 17 of <see cref="Box"/> with every layer on.
	/// </summary>
	/// <param name="at">When it finished.</param>
	/// <returns>The loaded area.</returns>
	private static LoadedArea LoadedAt17(DateTimeOffset at) => new(Box, LayerRules.ActiveAt(AllOn, 17), HouseNumbers: true, at);
	#endregion
}
