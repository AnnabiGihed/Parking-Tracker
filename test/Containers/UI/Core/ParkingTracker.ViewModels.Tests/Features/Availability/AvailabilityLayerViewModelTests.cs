using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Queries.GetAvailableSurfaces;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.ViewModels.Features.Availability;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AvailabilityLayerViewModel"/> on a fake clock: off by default, the choice kept with the account and
///              forgotten with it, the three kinds of empty answer told apart, the popup text of a drawn surface, a failed read and its retry,
///              the refresh at the lifetime of the answer, the pause in the background, the clear below the street zoom, no timer while the
///              layer is off, a stale answer never drawn, and nothing done after disposal.
/// </summary>
public sealed class AvailabilityLayerViewModelTests : IDisposable
{
	#region Static Instances
	/// <summary>
	/// An area around the Louise area, at a zoom where streets are drawn.
	/// </summary>
	private static readonly MapBounds Bounds = new(50.82, 4.35, 50.83, 4.37);

	/// <summary>
	/// A small area inside <see cref="Bounds"/>, which a pan can reach without leaving the box that was read.
	/// </summary>
	private static readonly MapBounds Inside = new(50.824, 4.358, 50.826, 4.362);

	/// <summary>
	/// A surface of an available segment.
	/// </summary>
	private static readonly ZoneSurface Surface = new("1", "Rue X", "X-straat", "IXELLES", 1, null, new SurfaceShape([]), "k1");
	#endregion

	#region Fields
	/// <summary>
	/// The mediator substitute that answers the query of the layer.
	/// </summary>
	private readonly ISender sender = Substitute.For<ISender>();

	/// <summary>
	/// The client configuration, which offers sharing unless a test says otherwise.
	/// </summary>
	private readonly IClientConfigProvider config = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// The status of the network, which is online.
	/// </summary>
	private readonly INetworkStatus network = Substitute.For<INetworkStatus>();

	/// <summary>
	/// The preferences endpoint of the account.
	/// </summary>
	private readonly IPreferencesClient preferences = Substitute.For<IPreferencesClient>();

	/// <summary>
	/// The notice of an account change.
	/// </summary>
	private readonly AccountDataResetNotice reset = new();

	/// <summary>
	/// The fake clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The layer under test.
	/// </summary>
	private readonly AvailabilityLayerViewModel layer;

	/// <summary>
	/// What the layer drew, one entry per drawing, in order.
	/// </summary>
	private readonly List<IReadOnlyList<MapSurface>> drawings = [];
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityLayerViewModelTests"/> class.
	/// </summary>
	public AvailabilityLayerViewModelTests()
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { Availability = true });
		network.IsOnline.Returns(true);
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null)));
		var visibility = Substitute.For<IAppVisibility>();
		visibility.IsVisible.Returns(true);
		layer = new AvailabilityLayerViewModel(sender, config, network, visibility, preferences, reset, clock);
		layer.LayerUpdated += (_, e) => drawings.Add(e.Surfaces);
	}
	#endregion

	#region Choice Tests
	/// <summary>
	/// Verifies that the layer is off by default and asks nothing, whatever the view.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_Default_ShouldBeOffAndAskNothing()
	{
		await layer.LoadSwitchAsync();
		layer.HandleViewChanged(Bounds, 16);
		clock.Advance(TimeSpan.FromSeconds(1));

		layer.IsOn.Should().BeFalse();
		await sender.DidNotReceive().Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the choice is read from the preferences of the account, and the layer then reads.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_SavedChoiceOn_ShouldTurnTheLayerOnAndRead()
	{
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, ShowAvailabilityLayer: true)));
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);

		await layer.LoadSwitchAsync();

		layer.IsOn.Should().BeTrue();
		drawings.Should().ContainSingle().Which.Should().HaveCount(1);
	}

	/// <summary>
	/// Verifies that turning the layer on is saved with the account, as that field alone, and not in the device storage.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetOn_ShouldSaveTheChoiceWithTheAccount()
	{
		Answer(AvailabilityLayerState.NoRecentSpot, []);

		await layer.SetOnAsync(true);

		await preferences.Received(1).SaveAsync(Arg.Is<PreferencesDocument>(d => d.ShowAvailabilityLayer == true && d.Language == null && d.ShareAvailability == null), Arg.Any<CancellationToken>());
		layer.IsOn.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that when the save fails the choice stays for the session, as the other layer switches do, and the status line says it was not
	/// saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetOn_SaveFails_ShouldKeepTheChoiceAndSayItWasNotSaved()
	{
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")));

		await layer.SetOnAsync(true);

		layer.IsOn.Should().BeTrue();
		layer.StatusText.Should().Be(AvailabilityTexts.SaveFailed);
	}

	/// <summary>
	/// Verifies that a read of the choice that was answered after a newer choice does not overwrite the choice.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_AnsweredAfterANewerChoice_ShouldNotOverwriteIt()
	{
		var slow = new TaskCompletionSource<Result<PreferencesDocument>>();
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(slow.Task);

		var loading = layer.LoadSwitchAsync();
		await layer.SetOnAsync(true);
		slow.SetResult(Result.Success(new PreferencesDocument(null, ShowAvailabilityLayer: false)));
		await loading;

		layer.IsOn.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that an account change forgets the choice and clears the layer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AccountReset_ShouldForgetTheChoiceAndClearTheLayer()
	{
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);
		await layer.SetOnAsync(true);

		reset.Raise();

		layer.IsOn.Should().BeFalse();
		drawings[^1].Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that after an account change the choice of the new account is read and turns the layer on, without opening the screen again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AccountReset_NewAccountHasTheLayerOn_ShouldTurnItOnAndRead()
	{
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);
		await layer.LoadSwitchAsync();
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, ShowAvailabilityLayer: true)));

		reset.Raise();

		layer.IsOn.Should().BeTrue();
		drawings[^1].Should().ContainSingle();
	}
	#endregion

	#region Drawing Tests
	/// <summary>
	/// Verifies that an available segment is drawn with the popup text, in the status line and on the map.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetOn_WithAvailableSegment_ShouldDrawItWithThePopupText()
	{
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);

		await layer.SetOnAsync(true);

		var drawn = drawings[^1].Should().ContainSingle().Subject;
		drawn.Style.Should().Be(MapLayerDrawings.AvailableStyle);
		drawn.Popup.Should().Contain(AvailabilityTexts.PopupText);
		layer.StatusText.Should().Be(AvailabilityTexts.StatusShowing);
	}

	/// <summary>
	/// Verifies that not-enabled and no-recent-spot are told apart and draw nothing.
	/// </summary>
	/// <param name="state">The answer.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(AvailabilityLayerState.NotEnabled)]
	[InlineData(AvailabilityLayerState.NoRecentSpot)]
	public async Task SetOn_EmptyAnswer_ShouldTellTheReason(AvailabilityLayerState state)
	{
		Answer(state, []);
		layer.HandleViewChanged(Bounds, 16);

		await layer.SetOnAsync(true);

		drawings[^1].Should().BeEmpty();
		layer.StatusText.Should().Be(state == AvailabilityLayerState.NotEnabled ? AvailabilityTexts.StatusNotEnabled : AvailabilityTexts.StatusNoRecentSpot);
	}

	/// <summary>
	/// Verifies that a failed read says so, draws nothing, differs from the other two texts, and is read again after the default lifetime.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetOn_ReadFails_ShouldSayCouldNotLoadAndRetryAfterTheDefaultLifetime()
	{
		sender.Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Failure<AvailableSurfaces>(new Error("ParkingApi.Unavailable", "x")), Result.Success(new AvailableSurfaces(AvailabilityLayerState.Showing, [Surface], AvailabilityRules.DefaultLifetime)));
		layer.HandleViewChanged(Bounds, 16);

		await layer.SetOnAsync(true);
		layer.StatusText.Should().NotBeEmpty().And.NotBe(AvailabilityTexts.StatusNoRecentSpot).And.NotBe(AvailabilityTexts.StatusNotEnabled);
		drawings[^1].Should().BeEmpty();
		clock.Advance(AvailabilityRules.DefaultLifetime);

		layer.StatusText.Should().Be(AvailabilityTexts.StatusShowing);
		await sender.Received(2).Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an exception of a read nobody awaits is observed: the layer says it could not load and nothing goes unobserved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_ThrowsInATimer_ShouldBeObservedAndShownAsCouldNotLoad()
	{
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);
		await layer.SetOnAsync(true);
		sender.Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>()).Returns<Result<AvailableSurfaces>>(_ => throw new InvalidOperationException("Down"));

		clock.Advance(AvailabilityRules.DefaultLifetime);

		layer.StatusText.Should().NotBe(AvailabilityTexts.StatusShowing).And.NotBeEmpty();
	}

	/// <summary>
	/// Verifies that an answer that is no longer the newest is never drawn.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_OlderAnswerArrivesLast_ShouldNotBeDrawn()
	{
		var slow = new TaskCompletionSource<Result<AvailableSurfaces>>();
		sender.Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>()).Returns(slow.Task, Task.FromResult(Result.Success(new AvailableSurfaces(AvailabilityLayerState.NoRecentSpot, [], AvailabilityRules.DefaultLifetime))));
		layer.HandleViewChanged(Bounds, 16);

		var older = layer.SetOnAsync(true);
		await layer.RefreshAsync();
		slow.SetResult(Result.Success(new AvailableSurfaces(AvailabilityLayerState.Showing, [Surface], AvailabilityRules.DefaultLifetime)));
		await older;

		drawings.Should().OnlyContain(drawing => drawing.Count == 0);
		layer.StatusText.Should().Be(AvailabilityTexts.StatusNoRecentSpot);
	}
	#endregion

	#region Timer Tests
	/// <summary>
	/// Verifies that the layer reads again when the lifetime of the answer is over, and not before.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetOn_Showing_ShouldReadAgainAtTheLifetime()
	{
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);
		await layer.SetOnAsync(true);

		clock.Advance(TimeSpan.FromSeconds(59));
		await sender.Received(1).Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
		clock.Advance(TimeSpan.FromSeconds(1));

		await sender.Received(2).Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that nothing is read while the app is in the background, and that it reads again when it returns.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PauseForBackground_ShouldStopReadingUntilResumed()
	{
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);
		await layer.SetOnAsync(true);

		layer.PauseForBackground();
		clock.Advance(TimeSpan.FromMinutes(5));
		await sender.Received(1).Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
		await layer.ResumeFromBackgroundAsync();

		await sender.Received(2).Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the layer is hidden when the server does not offer the feature: nothing is read and no timer is armed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetOn_NotOffered_ShouldAskNothingAndArmNoTimer()
	{
		config.Current.Returns(ClientConfigSnapshot.Default);
		layer.HandleViewChanged(Bounds, 16);

		await layer.SetOnAsync(true);
		clock.Advance(TimeSpan.FromMinutes(5));

		layer.IsOffered.Should().BeFalse();
		await sender.DidNotReceive().Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that turning the layer off clears it and leaves no timer armed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetOn_TurnedOff_ShouldClearTheLayerAndArmNoTimer()
	{
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);
		await layer.SetOnAsync(true);
		clock.Advance(LayerRules.Debounce);

		await layer.SetOnAsync(false);
		clock.Advance(TimeSpan.FromMinutes(5));

		drawings[^1].Should().BeEmpty();
		await sender.Received(1).Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that streets are not asked for below the zoom where they are drawn.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetOn_ZoomedOut_ShouldAskNothing()
	{
		layer.HandleViewChanged(Bounds, 12);

		await layer.SetOnAsync(true);

		await sender.DidNotReceive().Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a pan that stays inside the box that was read reads nothing, and a pan that leaves it reads after the debounce.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandleViewChanged_Pan_ShouldReadOnlyAfterLeavingTheBoxAndThePause()
	{
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);
		await layer.SetOnAsync(true);

		layer.HandleViewChanged(Inside, 16);
		clock.Advance(LayerRules.Debounce);
		await sender.Received(1).Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
		layer.HandleViewChanged(new MapBounds(51.0, 4.5, 51.01, 4.52), 16);
		clock.Advance(LayerRules.Debounce - TimeSpan.FromMilliseconds(1));
		await sender.Received(1).Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
		clock.Advance(TimeSpan.FromMilliseconds(1));

		await sender.Received(2).Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a zoom out below the street zoom clears the layer even when the view is still inside the box that was read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandleViewChanged_ZoomOutInsideTheBox_ShouldClearTheLayer()
	{
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);
		await layer.SetOnAsync(true);

		layer.HandleViewChanged(Inside, 12);
		clock.Advance(LayerRules.Debounce);

		drawings[^1].Should().BeEmpty();
		layer.StatusText.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that after disposal nothing is read or drawn, whatever a timer or a call does.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Dispose_ShouldStopEverything()
	{
		Answer(AvailabilityLayerState.Showing, [Surface]);
		layer.HandleViewChanged(Bounds, 16);
		await layer.SetOnAsync(true);
		var drawn = drawings.Count;

		layer.Dispose();
		clock.Advance(TimeSpan.FromMinutes(5));
		layer.HandleViewChanged(Bounds, 16);
		await layer.RefreshAsync();
		await layer.LoadSwitchAsync();
		await layer.SetOnAsync(false);

		drawings.Should().HaveCount(drawn);
		await sender.Received(1).Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region IDisposable Implementation
	/// <summary>
	/// Releases the layer.
	/// </summary>
	public void Dispose()
	{
		layer.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes the query answer with a state and surfaces, valid for 60 seconds.
	/// </summary>
	/// <param name="state">The state.</param>
	/// <param name="surfaces">The surfaces.</param>
	private void Answer(AvailabilityLayerState state, IReadOnlyList<ZoneSurface> surfaces)
	{
		sender.Send(Arg.Any<GetAvailableSurfacesQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new AvailableSurfaces(state, surfaces, TimeSpan.FromSeconds(60))));
	}
	#endregion
}
