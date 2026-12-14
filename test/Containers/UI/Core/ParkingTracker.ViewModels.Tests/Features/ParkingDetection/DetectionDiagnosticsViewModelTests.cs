using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;
using ParkingTracker.ViewModels.Features.ParkingDetection;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Tests.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="DetectionDiagnosticsViewModel"/>: the switch reaches the memory and empties it when switched off,
///              the lines come newest first in words, each kind of event reads as text, the state follows the watcher, the screen is told
///              of each change and no longer after the scope ended, and every text of the diagnostics view exists in French and Dutch.
/// </summary>
public sealed class DetectionDiagnosticsViewModelTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The fake clock the memory and the watcher read.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The provider that supplies the scopes of the watcher.
	/// </summary>
	private readonly ServiceProvider provider = new ServiceCollection().BuildServiceProvider();

	/// <summary>
	/// The memory under the view model.
	/// </summary>
	private readonly DetectionDiagnostics diagnostics;

	/// <summary>
	/// The watcher that knows the state.
	/// </summary>
	private readonly ParkingWatcher watcher;

	/// <summary>
	/// The view model under test.
	/// </summary>
	private readonly DetectionDiagnosticsViewModel viewModel;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DetectionDiagnosticsViewModelTests"/> class.
	/// </summary>
	public DetectionDiagnosticsViewModelTests()
	{
		diagnostics = new DetectionDiagnostics(clock);
		watcher = new ParkingWatcher(provider.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<ParkingWatcher>.Instance, Substitute.For<ISettingsStore>(), diagnostics);
		viewModel = new DetectionDiagnosticsViewModel(diagnostics, watcher);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		viewModel.Dispose();
		provider.Dispose();
	}
	#endregion

	#region Switch Tests
	/// <summary>
	/// Verifies that the row says off by default, and on with the number of events once switched on.
	/// </summary>
	[Fact]
	public void RowSubtitle_OffThenOn_ShouldSayOffThenCountTheEvents()
	{
		viewModel.RowSubtitle.Should().Be("Off");

		viewModel.SetEnabled(true);
		diagnostics.RecordTripConfirmed();

		viewModel.IsEnabled.Should().BeTrue();
		viewModel.RowSubtitle.Should().Be("On, 1 events");
	}

	/// <summary>
	/// Verifies that switching off empties the list, and that the clear button empties it while the switch stays on.
	/// </summary>
	[Fact]
	public void SetEnabledAndClear_ShouldEmptyTheList()
	{
		viewModel.SetEnabled(true);
		diagnostics.RecordTripConfirmed();
		viewModel.Clear();
		viewModel.Lines.Should().BeEmpty();
		viewModel.IsEnabled.Should().BeTrue();
		diagnostics.RecordTripConfirmed();

		viewModel.SetEnabled(false);

		viewModel.Lines.Should().BeEmpty();
	}
	#endregion

	#region Line Tests
	/// <summary>
	/// Verifies that the lines come newest first and that every kind of event reads as words, with no code left in them.
	/// </summary>
	[Fact]
	public void Lines_EveryKind_ShouldBeWordsNewestFirst()
	{
		viewModel.SetEnabled(true);
		diagnostics.RecordStateChange(MobilityState.Walking, MobilityState.Starting);
		diagnostics.RecordTransition(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		diagnostics.RecordTransition(new MotionTransition(MotionActivity.Walking, false, clock.GetUtcNow()));
		diagnostics.RecordMode(ParkingTrackingMode.Active);
		diagnostics.RecordTripConfirmed();
		diagnostics.RecordVehicleKind(VehicleKind.Car, 12);
		diagnostics.RecordVehicleKind(VehicleKind.Other, 803);
		diagnostics.RecordParkingFound();
		diagnostics.RecordRideEnded();
		diagnostics.RecordDepartureSuppressed();
		diagnostics.RecordDepartureAnswered(DroveAwayOutcome.Notified);

		var texts = viewModel.Lines.Select(line => line.Text).ToList();

		texts.Should().Equal(
			"Departure check: you drove away, notified",
			"Departure not checked: the trip began away from your car",
			"Ride in another vehicle ended: nothing saved",
			"Parking found",
			"Vehicle: not your car (the trip began 800 m from it)",
			"Vehicle: your car (the trip began 10 m from it)",
			"Trip confirmed",
			"Tracking: Following closely",
			"Activity ended: Walking",
			"Activity started: In a vehicle",
			"State: A trip may be starting (was On foot or still)");
		viewModel.Lines[0].Time.Should().MatchRegex(@"^\d{2}:\d{2}:\d{2}$");
	}

	/// <summary>
	/// Verifies that a code that no text is known for is shown as it is instead of failing.
	/// </summary>
	[Fact]
	public void ToLine_UnknownCode_ShouldShowTheCode()
	{
		var line = DetectionDiagnosticsViewModel.ToLine(new DetectionEvent(clock.GetUtcNow(), DetectionEventKind.ModeChanged, "Sleeping", null, null));

		line.Text.Should().Be("Tracking: Sleeping");
	}

	/// <summary>
	/// Verifies that every mobility state has its own words.
	/// </summary>
	[Fact]
	public void TextOf_EveryState_ShouldGiveDistinctWords()
	{
		Enum.GetValues<MobilityState>().Select(DetectionDiagnosticsViewModel.TextOf).Distinct(StringComparer.Ordinal).Should().HaveCount(Enum.GetValues<MobilityState>().Length);
	}

	/// <summary>
	/// Verifies that the state line follows the watcher.
	/// </summary>
	[Fact]
	public void StateText_AfterATransition_ShouldFollowTheWatcher()
	{
		viewModel.StateText.Should().Be("Unknown");

		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));

		viewModel.StateText.Should().Be("A trip may be starting");
	}
	#endregion

	#region Change Tests
	/// <summary>
	/// Verifies that the screen is told when the memory changes and when the state changes, also while the recording is off.
	/// </summary>
	[Fact]
	public void Changed_MemoryOrStateChanges_ShouldBeRaised()
	{
		var raised = 0;
		viewModel.Changed += (_, _) => raised++;

		viewModel.SetEnabled(true);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));

		raised.Should().BeGreaterThanOrEqualTo(3);
	}

	/// <summary>
	/// Verifies that a view model that was disposed no longer tells the screen.
	/// </summary>
	[Fact]
	public void Dispose_ThenAChange_ShouldNotRaiseChanged()
	{
		var raised = 0;
		viewModel.Changed += (_, _) => raised++;
		viewModel.Dispose();

		diagnostics.SetEnabled(true);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));

		raised.Should().Be(0);
	}
	#endregion

	#region Translation Tests
	/// <summary>
	/// Verifies that the texts of the view are written in French and Dutch: a text with and without an argument.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="title">The expected title.</param>
	/// <param name="vehicle">The expected line of a trip that began 800 m from the car.</param>
	[Theory]
	[InlineData("fr", "Diagnostic de la détection", "Véhicule : pas votre voiture (le trajet a commencé à 800 m de celle-ci)")]
	[InlineData("nl", "Detectiediagnose", "Voertuig: niet je auto (de rit begon op 800 m ervan)")]
	public void DetectionDiagnosticsTexts_TitleAndVehicleLine_ShouldBeWrittenInTheLanguage(string language, string title, string vehicle)
	{
		var culture = CultureInfo.GetCultureInfo(language);

		DetectionDiagnosticsTexts.ResourceManager.GetString(nameof(DetectionDiagnosticsTexts.Title), culture).Should().Be(title);
		var template = DetectionDiagnosticsTexts.ResourceManager.GetString(nameof(DetectionDiagnosticsTexts.EventVehicleOther), culture);
		template.Should().NotBeNull($"the vehicle event must have a translation in '{language}'");
		string.Format(culture, template, 800).Should().Be(vehicle);
	}
	#endregion
}
