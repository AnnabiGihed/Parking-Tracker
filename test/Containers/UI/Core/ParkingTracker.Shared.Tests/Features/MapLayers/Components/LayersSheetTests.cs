using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.MapLayers.Queries.GetMapLayers;
using ParkingTracker.Application.Features.SpotDecisions.Queries.GetAreaStatuses;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;
using ParkingTracker.Domain.Features.MapLayers.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Surfaces;
using ParkingTracker.Shared.Features.MapLayers.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Availability;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;
using Radzen.Blazor;

namespace ParkingTracker.Shared.Tests.Features.MapLayers.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Component tests for the layers sheet (ui-design.md screen 11), a bottom sheet built from Radzen components: one switch
///              per layer that shows the saved layers and saves a change through the view model, the sheet that opens and closes through
///              its view model, the legend as tone chips, and the state line with the offline text and the failed layers.
/// </summary>
public sealed class LayersSheetTests : UiTestContext
{
	#region Constants
	/// <summary>
	/// An area around the Louise area, at street level.
	/// </summary>
	private static readonly MapBounds Bounds = new(50.82, 4.35, 50.83, 4.37);
	#endregion

	#region Switch Tests
	/// <summary>
	/// Verifies that a switch of the sheet is saved through the settings store.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Toggle_CarParksSwitch_ShouldSaveTheSwitches()
	{
		var host = await OpenAsync();

		await host.Find("[data-layer=carparks]").ClickAsync();

		_ = Settings.Received(1).SaveLayersAsync(new LayerSettings(true, true, true, true, false));
		Resolve<MapLayersViewModel>().Switches.CarParks.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the switches show the saved layers.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SavedLayers_ShouldSetEachSwitch()
	{
		Settings.GetLayersAsync().Returns(new LayerSettings(false, true, false, true, true));
		await Resolve<MapLayersViewModel>().LoadSwitchesAsync();

		var host = await OpenAsync();

		host.FindComponents<RadzenSwitch>().Select(toggle => toggle.Instance.Value).Should().Equal(false, true, false, true, true);
	}

	/// <summary>
	/// Verifies that turning a switch off saves the layer as off.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Toggle_StreetsSwitchOn_ShouldSaveItOff()
	{
		var host = await OpenAsync();

		await host.Find("[data-layer=streets]").ClickAsync();

		_ = Settings.Received(1).SaveLayersAsync(new LayerSettings(false, true, true, false, false));
		host.FindComponents<RadzenSwitch>()[0].Instance.Value.Should().BeFalse();
	}
	#endregion

	#region Availability Layer Tests
	/// <summary>
	/// Verifies that the switch of the layer of recently freed spots is not drawn while the server does not offer the feature.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_AvailabilityNotOffered_ShouldNotShowItsSwitch()
	{
		var host = await OpenAsync();

		host.FindAll("[data-layer=availability]").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the switch is drawn off when the server offers the feature, and that turning it on is kept in the view model.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Toggle_AvailabilityOffered_ShouldTurnTheLayerOn()
	{
		Config.Current.Returns(ClientConfigSnapshot.Default with { Availability = true });
		var host = await OpenAsync();
		host.FindAll("[data-layer=availability]").Should().HaveCount(1);
		host.Find("[data-layer=availability]").GetAttribute("aria-label").Should().Be(AvailabilityTexts.LayerName);

		await host.Find("[data-layer=availability]").ClickAsync();

		Resolve<AvailabilityLayerViewModel>().IsOn.Should().BeTrue();
	}
	#endregion

	#region Occupied Space Tests
	/// <summary>
	/// Verifies that the legend explains the red points, and that a white one means no information, only while the server offers them.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_OccupiedSpaces_ShouldExplainThePointsOnlyWhenOffered()
	{
		var host = await OpenAsync();
		host.FindAll("#occupiedLegend").Should().BeEmpty();

		Config.Current.Returns(ClientConfigSnapshot.Default with { OccupiedSpaces = true });
		await host.InvokeAsync(() => Config.Changed += Raise.Event());

		await host.WaitForAssertionAsync(() => host.Find("#occupiedLegend").TextContent.Should().Contain(OccupiedSpaceTexts.LegendOccupied).And.Contain(OccupiedSpaceTexts.LegendNoInformation));
	}
	#endregion

	#region Layout Tests
	/// <summary>
	/// Verifies that the sheet draws nothing until it is opened, and then lists the five layers and the legend as tone chips.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_ShouldListFiveLayersAndTheLegendAsToneChips()
	{
		var host = RenderInDialogHost<LayersSheet>();
		host.FindAll("#layersPanel").Should().BeEmpty();

		host = await OpenAsync(host);

		host.FindAll(".switch").Should().HaveCount(5);
		host.FindComponents<RadzenSwitch>().Should().HaveCount(5);
		host.FindAll("#layersLegend .chip").Select(chip => chip.TextContent).Should().Equal("Free for you", "Free for all", "Free right now", "Check number", "Disc", "Pay", "Red zone");
		host.FindAll("#layersLegend .chip").Select(chip => chip.ClassList.Single(name => name.StartsWith("tone-", StringComparison.Ordinal))).Distinct(StringComparer.Ordinal).Should().BeEquivalentTo("tone-free", "tone-check", "tone-pay");
	}

	/// <summary>
	/// Verifies that closing the sheet through its view model removes it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Close_ThroughTheViewModel_ShouldRemoveTheSheet()
	{
		var host = await OpenAsync();

		await host.InvokeAsync(Resolve<LayersSheetViewModel>().Close);

		await host.WaitForAssertionAsync(() => host.FindAll("#layersPanel").Should().BeEmpty());
	}
	#endregion

	#region State Line Tests
	/// <summary>
	/// Verifies that offline the state line says that no live layers are shown.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_Offline_ShouldSayOfflineInTheStateLine()
	{
		Network.IsOnline.Returns(false);
		var cut = await OpenAsync();

		await RefreshAsync(cut);

		cut.Find("#layerState").TextContent.Should().Be("offline: no live layers");
	}

	/// <summary>
	/// Verifies that zoomed out the state line tells to zoom in.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_ZoomedOut_ShouldHintToZoomIn()
	{
		var cut = await OpenAsync();

		await RefreshAsync(cut, zoom: 14);

		cut.Find("#layerState").TextContent.Should().Contain("Zoom in to see where your card works");
	}

	/// <summary>
	/// Verifies that a layer that failed is named in the state line.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_LayerFails_ShouldNameItInTheStateLine()
	{
		var cut = await OpenAsync();

		await RefreshAsync(cut, failures: new Dictionary<string, string>(StringComparer.Ordinal) { ["works"] = "Mobility.Unavailable" });

		cut.Find("#layerState").TextContent.Should().Be("some layers failed: Roadworks & events: unavailable");
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Renders the sheet in a dialog host and opens it.
	/// </summary>
	/// <param name="host">The dialog host, or <see langword="null"/> to render a new one.</param>
	/// <returns>The dialog host that holds the open sheet.</returns>
	private async Task<IRenderedComponent<Radzen.Blazor.RadzenDialog>> OpenAsync(IRenderedComponent<Radzen.Blazor.RadzenDialog>? host = null)
	{
		host ??= RenderInDialogHost<LayersSheet>();
		await host.InvokeAsync(Resolve<LayersSheetViewModel>().Open).ConfigureAwait(false);
		await host.WaitForAssertionAsync(() => host.FindAll(".rz-dialog.app-sheet #layersPanel").Should().HaveCount(1)).ConfigureAwait(false);
		return host;
	}

	/// <summary>
	/// Gives the view model a saved card and a map view, then loads the layers.
	/// </summary>
	/// <param name="cut">The dialog host that holds the open sheet.</param>
	/// <param name="zoom">The zoom of the map.</param>
	/// <param name="failures">The layers the answer reports as failed, with their messages.</param>
	/// <returns>A task that completes when the layers were loaded.</returns>
	private async Task RefreshAsync(IRenderedComponent<Radzen.Blazor.RadzenDialog> cut, double zoom = 16, Dictionary<string, string>? failures = null)
	{
		Settings.GetCardAsync().Returns(new ParkingCard("etterbeek", null, new CardPeriod(null, null), [], [], []));
		Sender.Send(Arg.Any<GetAreaStatusesQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<SurfaceStatus>>([]));
		Sender.Send(Arg.Any<GetMapLayersQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new GetMapLayersResponse([], [], [], [], [], failures ?? new(StringComparer.Ordinal))));
		var layers = Resolve<MapLayersViewModel>();
		layers.HandleViewChanged(Bounds, zoom);

		await cut.InvokeAsync(layers.RefreshAsync).ConfigureAwait(false);
	}
	#endregion
}
