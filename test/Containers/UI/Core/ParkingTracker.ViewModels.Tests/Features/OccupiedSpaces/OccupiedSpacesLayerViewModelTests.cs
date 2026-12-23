using NSubstitute;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Queries.ReadOccupiedSpaces;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.OccupiedSpaces;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="OccupiedSpacesLayerViewModel"/> on a fake clock: the red points follow the switch of the parking spaces,
///              the zoom, the network and the server switch, are read again every minute, and are removed rather than left when they can no
///              longer be trusted.
/// </summary>
public sealed class OccupiedSpacesLayerViewModelTests : IDisposable
{
	#region Static Instances
	/// <summary>
	/// An area around the Louise area.
	/// </summary>
	private static readonly MapBounds Bounds = new(50.82, 4.35, 50.83, 4.37);

	/// <summary>
	/// An area away from <see cref="Bounds"/>.
	/// </summary>
	private static readonly MapBounds Elsewhere = new(50.86, 4.35, 50.87, 4.37);
	#endregion

	#region Fields
	/// <summary>
	/// The view models and ports the layer uses.
	/// </summary>
	private readonly UiFixture ui = new();

	/// <summary>
	/// The client configuration, which offers the feature unless a test says otherwise.
	/// </summary>
	private readonly IClientConfigProvider config = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// The number of points of every drawing, in order.
	/// </summary>
	private readonly List<int> drawings = [];

	/// <summary>
	/// The layer under test.
	/// </summary>
	private readonly OccupiedSpacesLayerViewModel layer;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpacesLayerViewModelTests"/> class with one occupied space on the server.
	/// </summary>
	public OccupiedSpacesLayerViewModelTests()
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { OccupiedSpaces = true });
		Answer(Result.Success<IReadOnlyList<GeoPoint>>([UiFixture.Here]));
		layer = new OccupiedSpacesLayerViewModel(ui.Sender, config, ui.Layers, ui.Network, ui.ResetNotice, ui.Clock);
		layer.LayerUpdated += (_, e) =>
		{
			e.Layer.Should().Be(OccupiedSpacesLayerViewModel.LayerName);
			drawings.Add(e.Points.Count);
		};
	}
	#endregion

	#region Drawing Tests
	/// <summary>
	/// Verifies that the spaces are read a moment after the map stopped moving, for the box around the view.
	/// </summary>
	[Fact]
	public void ViewChanged_AtTheZoomOfTheSpaces_ShouldDrawAfterThePause()
	{
		layer.HandleViewChanged(Bounds, LayerRules.SpacesMinZoom);
		drawings.Should().BeEmpty();

		ui.Clock.Advance(LayerRules.Debounce);

		drawings.Should().Equal(1);
		_ = ui.Sender.Received(1).Send(Arg.Is<ReadOccupiedSpacesQuery>(query => query.South < Bounds.South && query.North > Bounds.North), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that below the zoom of the spaces the points are removed and nothing is read.
	/// </summary>
	[Fact]
	public void ViewChanged_ZoomedOut_ShouldRemoveThePoints()
	{
		ShowOnePoint();

		layer.HandleViewChanged(Bounds, LayerRules.SpacesMinZoom - 1);
		ui.Clock.Advance(LayerRules.Debounce);

		drawings.Should().Equal(1, 0);
		Reads().Should().Be(1);
	}

	/// <summary>
	/// Verifies that a move inside the box that was read asks nothing, and a move out of it reads again.
	/// </summary>
	[Fact]
	public void ViewChanged_InsideThenOutsideTheBox_ShouldReadOnlyOutside()
	{
		ShowOnePoint();

		layer.HandleViewChanged(new MapBounds(50.822, 4.355, 50.828, 4.365), 18);
		ui.Clock.Advance(LayerRules.Debounce);
		Reads().Should().Be(1);

		layer.HandleViewChanged(Elsewhere, 18);
		ui.Clock.Advance(LayerRules.Debounce);
		Reads().Should().Be(2);
	}

	/// <summary>
	/// Verifies that the points are read again every minute, so that a car that left disappears.
	/// </summary>
	[Fact]
	public void Minute_WhileOnScreen_ShouldReadAgain()
	{
		ShowOnePoint();
		Answer(Result.Success<IReadOnlyList<GeoPoint>>([]));

		ui.Clock.Advance(OccupiedSpacesLayerViewModel.RefreshInterval);

		drawings.Should().Equal(1, 0);
	}

	/// <summary>
	/// Verifies that a failed read removes the points and says so, and that the next minute tries again.
	/// </summary>
	[Fact]
	public void FailedRead_ShouldRemoveThePointsTellAndTryAgain()
	{
		ShowOnePoint();
		Answer(Result.Failure<IReadOnlyList<GeoPoint>>(new Error("ParkingApi.Unavailable", "down")));

		ui.Clock.Advance(OccupiedSpacesLayerViewModel.RefreshInterval);
		drawings.Should().Equal(1, 0);
		layer.StatusText.Should().NotBeEmpty();

		Answer(Result.Success<IReadOnlyList<GeoPoint>>([UiFixture.Here]));
		ui.Clock.Advance(OccupiedSpacesLayerViewModel.RefreshInterval);
		drawings.Should().Equal(1, 0, 1);
		layer.StatusText.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an answer overtaken by a later read is not drawn.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LateAnswer_ShouldNotBeDrawn()
	{
		layer.HandleViewChanged(Bounds, 18);
		var slow = new TaskCompletionSource<Result<IReadOnlyList<GeoPoint>>>();
		ui.Sender.Send(Arg.Any<ReadOccupiedSpacesQuery>(), Arg.Any<CancellationToken>()).Returns(slow.Task);
		var first = layer.RefreshAsync();
		Answer(Result.Success<IReadOnlyList<GeoPoint>>([]));
		await layer.RefreshAsync();

		slow.SetResult(Result.Success<IReadOnlyList<GeoPoint>>([UiFixture.Here]));
		await first;

		drawings.Should().Equal(0);
	}
	#endregion

	#region Switch Tests
	/// <summary>
	/// Verifies that switching the parking spaces off removes the red points, and on draws them again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SpacesSwitch_ShouldBeFollowed()
	{
		ShowOnePoint();

		await ui.Layers.SetLayerAsync("spaces", false);
		drawings.Should().Equal(1, 0);
		ui.Clock.Advance(OccupiedSpacesLayerViewModel.RefreshInterval);
		Reads().Should().Be(1);

		await ui.Layers.SetLayerAsync("spaces", true);
		drawings.Should().Equal(1, 0, 1);
	}

	/// <summary>
	/// Verifies that nothing is read while the server does not offer the feature, and that the points go when it stops.
	/// </summary>
	[Fact]
	public void ServerSwitch_ShouldBeFollowed()
	{
		ShowOnePoint();
		config.Current.Returns(ClientConfigSnapshot.Default);

		config.Changed += Raise.Event();
		ui.Clock.Advance(OccupiedSpacesLayerViewModel.RefreshInterval);

		drawings.Should().Equal(1, 0);
		layer.IsOffered.Should().BeFalse();
		Reads().Should().Be(1);
	}

	/// <summary>
	/// Verifies that the points are removed at once when the account changed, before the read of the next account answers.
	/// </summary>
	[Fact]
	public void AccountChanged_ShouldRemoveThePointsAtOnce()
	{
		ShowOnePoint();
		ui.Sender.Send(Arg.Any<ReadOccupiedSpacesQuery>(), Arg.Any<CancellationToken>()).Returns(new TaskCompletionSource<Result<IReadOnlyList<GeoPoint>>>().Task);

		ui.ResetNotice.Raise();

		drawings.Should().Equal(1, 0);
	}

	/// <summary>
	/// Verifies that nothing is read off screen, and that coming back reads at once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Background_ShouldPauseAndReadAgainOnReturn()
	{
		ShowOnePoint();

		layer.PauseForBackground();
		ui.Clock.Advance(OccupiedSpacesLayerViewModel.RefreshInterval * 3);
		Reads().Should().Be(1);

		await layer.ResumeFromBackgroundAsync();
		Reads().Should().Be(2);
	}

	/// <summary>
	/// Verifies that a move of the map during a read is read after the short wait, and not only a minute later.
	/// </summary>
	[Fact]
	public void MoveDuringARead_ShouldReadTheNewViewSoon()
	{
		var first = new TaskCompletionSource<Result<IReadOnlyList<GeoPoint>>>();
		ui.Sender.Send(Arg.Any<ReadOccupiedSpacesQuery>(), Arg.Any<CancellationToken>()).Returns(first.Task);
		layer.HandleViewChanged(Bounds, 18);
		ui.Clock.Advance(LayerRules.Debounce);

		layer.HandleViewChanged(new MapBounds(50.90, 4.40, 50.91, 4.41), 18);
		first.SetResult(Result.Success<IReadOnlyList<GeoPoint>>([]));
		ui.Clock.Advance(LayerRules.Debounce);

		Reads().Should().Be(2);
	}

	/// <summary>
	/// Verifies that off line the points are removed without a read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Offline_ShouldRemoveThePoints()
	{
		ShowOnePoint();
		ui.Network.IsOnline.Returns(false);

		await layer.RefreshAsync();

		drawings.Should().Equal(1, 0);
		Reads().Should().Be(1);
	}
	#endregion

	#region IDisposable Implementation
	/// <summary>
	/// Disposes the layer and the fixture.
	/// </summary>
	public void Dispose()
	{
		layer.Dispose();
		ui.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sets the answer of the server.
	/// </summary>
	/// <param name="answer">The answer.</param>
	private void Answer(Result<IReadOnlyList<GeoPoint>> answer)
	{
		ui.Sender.Send(Arg.Any<ReadOccupiedSpacesQuery>(), Arg.Any<CancellationToken>()).Returns(answer);
	}

	/// <summary>
	/// Shows the map at the zoom of the spaces and lets the first read draw its point.
	/// </summary>
	private void ShowOnePoint()
	{
		layer.HandleViewChanged(Bounds, 18);
		ui.Clock.Advance(LayerRules.Debounce);
	}

	/// <summary>
	/// Counts the reads that were sent.
	/// </summary>
	/// <returns>The number of reads.</returns>
	private int Reads() => ui.Sender.ReceivedCalls().Count(call => call.GetArguments()[0] is ReadOccupiedSpacesQuery);
	#endregion
}
