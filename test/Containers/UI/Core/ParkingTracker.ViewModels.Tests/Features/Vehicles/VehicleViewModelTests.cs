using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.Errors;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Charging;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Vehicles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Vehicles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="VehicleViewModel"/>: the saved vehicle fills the form, the plugs, battery and range show only for an
///              electric vehicle or a plug-in hybrid and are cleared when the fuel changes, the plate is written in capitals, a broken rule of the
///              domain is shown next to the form, a save and a removal show their toast and close the dialog, and the menu text and the changes
///              are passed on.
/// </summary>
public sealed class VehicleViewModelTests
{
	#region Test Infrastructure
	/// <summary>
	/// An electric car with plugs, a battery, a range and a plate.
	/// </summary>
	private static readonly VehicleDetails Electric = new("tesla", "Model 3", 2022, FuelType.Electric, EuroNorm.Unknown, new ChargingDetails([ChargingConnector.Type2, ChargingConnector.Ccs], 57.5, 450), "1ABC234");

	/// <summary>
	/// The reference data of the tests: two published makes, in the order the server publishes them.
	/// </summary>
	private static readonly ReferenceDataSet PublishedData = new([], [], [], [new VehicleMakeEntry("renault", "Renault", []), new VehicleMakeEntry("tesla", "Tesla", [])]);

	/// <summary>
	/// Builds the view model over a store that holds the given vehicle and a reference data that publishes two makes.
	/// </summary>
	/// <param name="stored">The vehicle the store holds, or <see langword="null"/> for none.</param>
	/// <returns>The view model, the store and the toast.</returns>
	private static (VehicleViewModel Vehicle, IVehicleStore Store, ToastViewModel Toast) Arrange(VehicleDetails? stored = null)
	{
		var referenceData = Substitute.For<IReferenceData>();
		referenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(PublishedData));
		return Arrange(referenceData, stored);
	}

	/// <summary>
	/// Builds the view model over a store that holds the given vehicle and the given reference data.
	/// </summary>
	/// <param name="referenceData">The reference data the view model reads the makes from.</param>
	/// <param name="stored">The vehicle the store holds, or <see langword="null"/> for none.</param>
	/// <param name="models">The car models port, or <see langword="null"/> for one that suggests none.</param>
	/// <returns>The view model, the store and the toast.</returns>
	private static (VehicleViewModel Vehicle, IVehicleStore Store, ToastViewModel Toast) Arrange(IReferenceData referenceData, VehicleDetails? stored, IVehicleModels? models = null)
	{
		var store = Substitute.For<IVehicleStore>();
		store.GetAsync(Arg.Any<CancellationToken>()).Returns(stored);
		store.SaveAsync(Arg.Any<VehicleDetails>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 17, 10, 0, 0, TimeSpan.Zero));
		var toast = new ToastViewModel(clock);
		return (new VehicleViewModel(store, referenceData, models ?? NoModels(), toast, clock), store, toast);
	}

	/// <summary>
	/// Builds a car models port that suggests none.
	/// </summary>
	/// <returns>The port.</returns>
	private static IVehicleModels NoModels()
	{
		var models = Substitute.For<IVehicleModels>();
		models.GetModelsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<VehicleModelOption>>([]));
		return models;
	}

	/// <summary>
	/// Builds a car models port with the models of the Tesla of the tests; any other make has none.
	/// </summary>
	/// <returns>The port.</returns>
	private static IVehicleModels TeslaModels()
	{
		var models = NoModels();
		models.GetModelsAsync("tesla", Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<VehicleModelOption>>(
		[
			new VehicleModelOption("MODEL Y", 2020, 2026),
			new VehicleModelOption("MODEL 3", 2017, 2026),
			new VehicleModelOption("MODEL S", 2013, 2026),
			new VehicleModelOption("ROADSTER", 2009, 2014),
			new VehicleModelOption("CYBERTRUCK", null, null),
		]));
		return models;
	}

	/// <summary>
	/// Builds the view model over the reference data of the tests and the given car models port.
	/// </summary>
	/// <param name="models">The car models port.</param>
	/// <param name="stored">The vehicle the store holds, or <see langword="null"/> for none.</param>
	/// <returns>The view model.</returns>
	private static VehicleViewModel ArrangeWithModels(IVehicleModels models, VehicleDetails? stored = null)
	{
		var referenceData = Substitute.For<IReferenceData>();
		referenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(PublishedData));
		return Arrange(referenceData, stored, models).Vehicle;
	}

	/// <summary>
	/// Fills the fields of a valid petrol car.
	/// </summary>
	/// <param name="vehicle">The view model.</param>
	private static void FillPetrol(VehicleViewModel vehicle)
	{
		vehicle.Make = "renault";
		vehicle.Model = " Clio ";
		vehicle.Year = 2019;
		vehicle.EuroNorm = EuroNorm.Euro6;
	}
	#endregion

	#region Low-Emission Zone Tests
	/// <summary>
	/// Builds the view model over reference data that publishes the diesel and petrol rules of Euro 5 and Euro 6.
	/// </summary>
	/// <param name="stored">The vehicle the store holds, or <see langword="null"/> for none.</param>
	/// <returns>The view model.</returns>
	private static VehicleViewModel ArrangeWithZone(VehicleDetails? stored = null)
	{
		static LowEmissionRule Rule(LowEmissionFuelGroup group, LowEmissionStep step, int? year) => new(group, step, year is not null, year is { } last ? new DateOnly(last, 12, 31) : null);
		var rules = new LowEmissionRules(new DateOnly(2026, 12, 28),
		[
			Rule(LowEmissionFuelGroup.Diesel, LowEmissionStep.Euro5, null),
			Rule(LowEmissionFuelGroup.Diesel, LowEmissionStep.Euro6, 2027),
			Rule(LowEmissionFuelGroup.Diesel, LowEmissionStep.Euro6d, 2029),
			Rule(LowEmissionFuelGroup.Petrol, LowEmissionStep.Euro5, 2029),
		]);
		var referenceData = Substitute.For<IReferenceData>();
		referenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(PublishedData with { LowEmissionZone = rules }));
		return Arrange(referenceData, stored).Vehicle;
	}

	/// <summary>
	/// Verifies that the line of the form follows the fuel and the standard, in each language.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <param name="allowed">The sentence of a Euro 6 diesel.</param>
	/// <param name="refused">The sentence of a Euro 5 diesel.</param>
	/// <param name="depends">The sentence of a Euro 5 hybrid.</param>
	/// <param name="unknown">The sentence without a standard.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("en", "Your vehicle may drive in the zone until 31 December 2027.", "Your vehicle may not drive in the zone.", "It depends: check the exact standard and, for a hybrid, the engine fuel", "Cannot tell")]
	[InlineData("fr", "Votre véhicule peut circuler dans la zone jusqu’au 31 décembre 2027.", "Votre véhicule ne peut pas circuler", "Cela dépend : vérifiez la norme exacte et, pour un hybride, le carburant du moteur", "Impossible à dire")]
	[InlineData("nl", "Je voertuig mag tot 31 december 2027 in de zone rijden.", "Je voertuig mag niet in de zone rijden.", "Dat hangt ervan af: controleer de exacte norm en, bij een hybride, de brandstof", "Niet te zeggen")]
	public async Task LowEmissionText_WhenFuelAndStandardChange_ShouldFollowThem(string language, string allowed, string refused, string depends, string unknown)
	{
		var previous = CultureInfo.CurrentUICulture;
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
		try
		{
			var vehicle = ArrangeWithZone();
			await vehicle.LoadAsync();

			vehicle.LowEmissionText.Should().StartWith(unknown);
			vehicle.SelectFuel(FuelType.Diesel);
			vehicle.EuroNorm = EuroNorm.Euro6;
			vehicle.LowEmissionText.Should().Be(allowed);
			vehicle.LowEmissionRulesText.Should().Contain("28");
			vehicle.EuroNorm = EuroNorm.Euro5;
			vehicle.LowEmissionText.Should().StartWith(refused);
			vehicle.SelectFuel(FuelType.Hybrid);
			vehicle.LowEmissionText.Should().StartWith(depends);
		}
		finally
		{
			CultureInfo.CurrentUICulture = previous;
		}
	}

	/// <summary>
	/// Verifies the short state and tone of the vehicle row for the saved vehicle, and none while no vehicle is saved.
	/// </summary>
	/// <param name="fuel">The fuel of the saved vehicle.</param>
	/// <param name="euro">The standard of the saved vehicle.</param>
	/// <param name="text">The expected state.</param>
	/// <param name="tone">The expected tone.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(FuelType.Diesel, EuroNorm.Euro6, "LEZ: allowed until 31 December 2027", "free")]
	[InlineData(FuelType.Electric, EuroNorm.Unknown, "LEZ: allowed", "free")]
	[InlineData(FuelType.Diesel, EuroNorm.Euro5, "LEZ: not allowed", "pay")]
	[InlineData(FuelType.Hybrid, EuroNorm.Euro5, "LEZ: depends, check the details", "check")]
	[InlineData(FuelType.Petrol, EuroNorm.Unknown, "LEZ: cannot tell", "unknown")]
	public async Task LowEmissionRow_SavedVehicle_ShouldShowItsState(FuelType fuel, EuroNorm euro, string text, string tone)
	{
		var vehicle = ArrangeWithZone(new VehicleDetails("renault", "Clio", 2020, fuel, euro, null, string.Empty));

		await vehicle.LoadAsync();

		vehicle.LowEmissionRowText.Should().Be(text);
		vehicle.LowEmissionRowTone.Should().Be(tone);
	}

	/// <summary>
	/// Verifies that without a saved vehicle the row has no state, and that without published rules the form cannot tell and shows no date.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LowEmission_WithoutVehicleAndRules_ShouldShowNoRowStateAndCannotTell()
	{
		var (vehicle, _, _) = Arrange();

		await vehicle.LoadAsync();
		vehicle.SelectFuel(FuelType.Diesel);
		vehicle.EuroNorm = EuroNorm.Euro6;

		vehicle.LowEmissionRowText.Should().BeNull();
		vehicle.LowEmissionRowTone.Should().BeNull();
		vehicle.LowEmissionText.Should().StartWith("Cannot tell");
		vehicle.LowEmissionRulesText.Should().BeEmpty();
	}
	#endregion

	#region Load Tests
	/// <summary>
	/// Verifies that nothing saved reads "Not set" and an empty form.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_NothingSaved_ShouldReadNotSet()
	{
		var (vehicle, _, _) = Arrange();

		await vehicle.LoadAsync();
		vehicle.Open();

		vehicle.HasVehicle.Should().BeFalse();
		vehicle.SummaryText.Should().Be("Not set");
		vehicle.Make.Should().BeEmpty();
		vehicle.Year.Should().BeNull();
		vehicle.Fuel.Should().Be(FuelType.Petrol);
		vehicle.ShowsChargingFields.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a saved vehicle fills the form on open and reads "Make Model · Year" in the menu.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_VehicleSaved_ShouldFillTheForm()
	{
		var (vehicle, _, _) = Arrange(Electric);
		await vehicle.LoadAsync();

		vehicle.Open();

		vehicle.IsOpen.Should().BeTrue();
		vehicle.HasVehicle.Should().BeTrue();
		vehicle.SummaryText.Should().Be("Tesla Model 3 · 2022");
		vehicle.Make.Should().Be("tesla");
		vehicle.Model.Should().Be("Model 3");
		vehicle.Year.Should().Be(2022);
		vehicle.Fuel.Should().Be(FuelType.Electric);
		vehicle.Connectors.Should().Equal(ChargingConnector.Type2, ChargingConnector.Ccs);
		vehicle.BatteryKwh.Should().Be(57.5);
		vehicle.RangeKm.Should().Be(450);
		vehicle.Plate.Should().Be("1ABC234");
		vehicle.ShowsChargingFields.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a vehicle without a model reads the make and the year only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SummaryText_NoModel_ShouldReadMakeAndYear()
	{
		var (vehicle, _, _) = Arrange(new VehicleDetails("other", null, 2010, FuelType.Diesel, EuroNorm.Euro4));

		await vehicle.LoadAsync();

		vehicle.SummaryText.Should().Be("Other · 2010");
	}

	/// <summary>
	/// Verifies that an unreadable vehicle is reported to the user and reads as none.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_Unreadable_ShouldToastTheMessage()
	{
		var (vehicle, store, toast) = Arrange();
		store.GetAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new SavedDataUnreadableException(SavedDataUnreadableException.VehicleMessage, "x", false));

		await vehicle.LoadAsync();

		toast.Message.Should().Be(SavedDataUnreadableException.VehicleMessage);
		vehicle.HasVehicle.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a refused read is reported with the general text.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_DatabaseRefused_ShouldToastTheGeneralText()
	{
		var (vehicle, store, toast) = Arrange();
		store.GetAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db"));

		await vehicle.LoadAsync();

		toast.Message.Should().Be(VehicleViewModel.ReadFailedText);
	}
	#endregion

	#region Field Tests
	/// <summary>
	/// Verifies that the plate is written in capitals while it is typed.
	/// </summary>
	[Fact]
	public void SetPlate_LowerCase_ShouldBeUpperCase()
	{
		var (vehicle, _, _) = Arrange();

		vehicle.SetPlate("1abc234");

		vehicle.Plate.Should().Be("1ABC234");
	}

	/// <summary>
	/// Verifies that the plugs, battery and range show only for an electric vehicle and a plug-in hybrid.
	/// </summary>
	/// <param name="fuel">The fuel.</param>
	/// <param name="shown">Whether the charging fields show.</param>
	[Theory]
	[InlineData(FuelType.Petrol, false)]
	[InlineData(FuelType.Diesel, false)]
	[InlineData(FuelType.Hybrid, false)]
	[InlineData(FuelType.Gas, false)]
	[InlineData(FuelType.Hydrogen, false)]
	[InlineData(FuelType.FlexFuel, false)]
	[InlineData(FuelType.PlugInHybrid, true)]
	[InlineData(FuelType.Electric, true)]
	public void SelectFuel_ShouldShowChargingFieldsOnlyForPlugIns(FuelType fuel, bool shown)
	{
		var (vehicle, _, _) = Arrange();

		vehicle.SelectFuel(fuel);

		vehicle.ShowsChargingFields.Should().Be(shown);
	}

	/// <summary>
	/// Verifies that switching from an electric vehicle to another fuel clears the plugs, battery and range, and keeps them for a plug-in hybrid.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SelectFuel_AwayFromPlugIn_ShouldClearTheChargingFields()
	{
		var (vehicle, _, _) = Arrange(Electric);
		await vehicle.LoadAsync();
		vehicle.Open();

		vehicle.SelectFuel(FuelType.PlugInHybrid);
		vehicle.Connectors.Should().HaveCount(2);
		vehicle.SelectFuel(FuelType.Diesel);

		vehicle.Connectors.Should().BeEmpty();
		vehicle.BatteryKwh.Should().BeNull();
		vehicle.RangeKm.Should().BeNull();
	}

	/// <summary>
	/// Verifies that the year bounds come from the domain and the clock.
	/// </summary>
	[Fact]
	public void YearBounds_ShouldBeFromTheDomainToNextYear()
	{
		var (vehicle, _, _) = Arrange();

		VehicleViewModel.MinimumYear.Should().Be(1950);
		vehicle.MaximumYear.Should().Be(2027);
	}

	/// <summary>
	/// Verifies that the lists of choices have the readable texts of the dialog.
	/// </summary>
	[Fact]
	public void Options_ShouldHaveReadableTexts()
	{
		VehicleOptions.Fuels.Select(option => option.Text).Should().Equal("Petrol", "Diesel", "Hybrid", "Plug-in hybrid", "Electric", "LPG / CNG");
		VehicleOptions.EuroNorms.Select(option => option.Text).Should().Equal("Euro 1", "Euro 2", "Euro 3", "Euro 4", "Euro 5", "Euro 6", "Unknown");
		VehicleOptions.Connectors.Select(option => option.Text).Should().Equal("Type 2", "CCS", "CHAdeMO", "Type 1");
	}

	/// <summary>
	/// Verifies that the makes of the form are the published makes with their published names, then "Other" last.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Makes_AfterLoad_ShouldBeThePublishedMakesThenOther()
	{
		var (vehicle, _, _) = Arrange();

		await vehicle.LoadMakesAsync();

		vehicle.Makes.Should().Equal(new VehicleOption<string>("renault", "Renault"), new VehicleOption<string>("tesla", "Tesla"), new VehicleOption<string>("other", "Other"));
	}

	/// <summary>
	/// Verifies that an unavailable reference data leaves only "Other" and tells the user why, and that the next call reads again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LoadMakes_ReferenceDataUnavailable_ShouldListOnlyOtherAndShowTheMessage()
	{
		var referenceData = Substitute.For<IReferenceData>();
		referenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(
			Result.Failure<ReferenceDataSet>(new Error("ReferenceData.Unavailable", "offline")),
			Result.Success(PublishedData));
		var (vehicle, _, _) = Arrange(referenceData, null);

		await vehicle.LoadMakesAsync();

		vehicle.Makes.Should().Equal(new VehicleOption<string>("other", "Other"));
		vehicle.FormError.Should().NotBeEmpty();

		await vehicle.LoadMakesAsync();

		vehicle.Makes.Should().HaveCount(3);
	}

	/// <summary>
	/// Verifies that a published list that is empty, as before the server seeded the makes, leaves only "Other" and no message.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LoadMakes_EmptyPublishedList_ShouldListOnlyOther()
	{
		var referenceData = Substitute.For<IReferenceData>();
		referenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new ReferenceDataSet([], [], [], [])));
		var (vehicle, _, _) = Arrange(referenceData, null);

		await vehicle.LoadMakesAsync();

		vehicle.Makes.Should().Equal(new VehicleOption<string>("other", "Other"));
		vehicle.FormError.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the menu text never shows the raw code of the make while the makes could not be read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SummaryText_MakesNotRead_ShouldLeaveTheMakeOut()
	{
		var referenceData = Substitute.For<IReferenceData>();
		referenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<ReferenceDataSet>(new Error("ReferenceData.Unavailable", "offline")));
		var (vehicle, _, _) = Arrange(referenceData, Electric);

		await vehicle.LoadAsync();

		vehicle.SummaryText.Should().Be("Model 3 · 2022");
	}

	/// <summary>
	/// Verifies that once the makes were read, a code that none of them names is shown as it is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SummaryText_MakesReadWithoutTheCode_ShouldFallBackToTheCode()
	{
		var referenceData = Substitute.For<IReferenceData>();
		referenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new ReferenceDataSet([], [], [], [])));
		var (vehicle, _, _) = Arrange(referenceData, Electric);

		await vehicle.LoadAsync();

		vehicle.SummaryText.Should().Be("tesla Model 3 · 2022");
	}
	#endregion

	#region Model Suggestion Tests
	/// <summary>
	/// Verifies that choosing a make reads its models and suggests them most registered first, and that nothing is suggested before a make is chosen.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SelectMake_WithModels_ShouldSuggestThemInTheOrderOfTheServer()
	{
		var vehicle = ArrangeWithModels(TeslaModels());
		await vehicle.LoadAsync();
		vehicle.ModelSuggestions.Should().BeEmpty();

		await vehicle.SelectMakeAsync("tesla");

		vehicle.Make.Should().Be("tesla");
		vehicle.ModelSuggestions.Should().Equal("MODEL Y", "MODEL 3", "MODEL S", "ROADSTER", "CYBERTRUCK");
	}

	/// <summary>
	/// Verifies that the models that were registered in the model year come first, in the order of the server, and a model without dates covers every year.
	/// </summary>
	/// <param name="year">The model year.</param>
	/// <param name="expected">The suggestions in the order expected.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(2012, new[] { "ROADSTER", "CYBERTRUCK", "MODEL Y", "MODEL 3", "MODEL S" })]
	[InlineData(2016, new[] { "MODEL S", "CYBERTRUCK", "MODEL Y", "MODEL 3", "ROADSTER" })]
	[InlineData(2022, new[] { "MODEL Y", "MODEL 3", "MODEL S", "CYBERTRUCK", "ROADSTER" })]
	public async Task ModelSuggestions_WithAYear_ShouldListTheModelsOfThatYearFirst(int year, string[] expected)
	{
		var vehicle = ArrangeWithModels(TeslaModels());
		await vehicle.SelectMakeAsync("tesla");

		vehicle.Year = year;

		vehicle.ModelSuggestions.Should().Equal(expected);
	}

	/// <summary>
	/// Verifies that the year is read when the suggestions are asked for, so a year typed after the make still orders them.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ModelSuggestions_YearEmptiedAgain_ShouldGoBackToTheOrderOfTheServer()
	{
		var vehicle = ArrangeWithModels(TeslaModels());
		await vehicle.SelectMakeAsync("tesla");
		vehicle.Year = 2012;

		vehicle.Year = null;

		vehicle.ModelSuggestions.Should().Equal("MODEL Y", "MODEL 3", "MODEL S", "ROADSTER", "CYBERTRUCK");
	}

	/// <summary>
	/// Verifies that another make replaces the suggestions, that a make without models and "Other" suggest nothing, and that the model
	/// already typed is kept.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SelectMake_AnotherMakeOrOther_ShouldReplaceTheSuggestionsAndKeepTheTypedModel()
	{
		var models = TeslaModels();
		var vehicle = ArrangeWithModels(models);
		await vehicle.SelectMakeAsync("tesla");
		vehicle.Model = "Typed by hand";

		await vehicle.SelectMakeAsync("renault");
		var afterRenault = vehicle.ModelSuggestions;
		await vehicle.SelectMakeAsync("other");
		var afterOther = vehicle.ModelSuggestions;
		await vehicle.SelectMakeAsync(null);

		afterRenault.Should().BeEmpty();
		afterOther.Should().BeEmpty();
		vehicle.Make.Should().BeEmpty();
		vehicle.ModelSuggestions.Should().BeEmpty();
		vehicle.Model.Should().Be("Typed by hand");
	}

	/// <summary>
	/// Verifies that choosing the same make again does not ask the port again, which keeps the memory of the port the only cache.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SelectMake_TheSameMakeTwice_ShouldAskThePortOnce()
	{
		var models = TeslaModels();
		var vehicle = ArrangeWithModels(models);

		await vehicle.SelectMakeAsync("tesla");
		await vehicle.SelectMakeAsync("tesla");

		_ = await models.Received(1).GetModelsAsync("tesla", Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the dialog opened on a saved vehicle suggests the models of its make once the form loads, and the credit is shown by the form.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LoadMakes_WithASavedMake_ShouldSuggestItsModels()
	{
		var vehicle = ArrangeWithModels(TeslaModels(), Electric);
		await vehicle.LoadAsync();
		vehicle.Open();

		await vehicle.LoadMakesAsync();

		vehicle.ModelSuggestions.Should().Contain("MODEL 3");
		VehicleViewModel.ModelSourceText.Should().Contain("RDW");
	}

	/// <summary>
	/// Verifies that a late answer for a make that is no longer chosen does not replace the suggestions of the make that is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SelectMake_LateAnswerOfAnotherMake_ShouldBeIgnored()
	{
		var slow = new TaskCompletionSource<IReadOnlyList<VehicleModelOption>>();
		var models = NoModels();
		models.GetModelsAsync("tesla", Arg.Any<CancellationToken>()).Returns(slow.Task);
		var vehicle = ArrangeWithModels(models);
		var pending = vehicle.SelectMakeAsync("tesla");

		await vehicle.SelectMakeAsync("renault");
		slow.SetResult([new VehicleModelOption("MODEL Y", 2020, 2026)]);
		await pending;

		vehicle.Make.Should().Be("renault");
		vehicle.ModelSuggestions.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the form is redrawn when the models arrive.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SelectMake_ShouldRaiseChangedWhenTheModelsArrive()
	{
		var vehicle = ArrangeWithModels(TeslaModels());
		var raised = 0;
		vehicle.Changed += (_, _) => raised++;

		await vehicle.SelectMakeAsync("tesla");

		raised.Should().BeGreaterThan(0);
	}
	#endregion

	#region Save Tests
	/// <summary>
	/// Verifies that a save maps the fields to the values of the domain, shows the toast and closes the dialog.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_ValidPetrolCar_ShouldSaveToastAndClose()
	{
		var (vehicle, store, toast) = Arrange();
		await vehicle.LoadMakesAsync();
		vehicle.Open();
		FillPetrol(vehicle);
		vehicle.SetPlate("1abc234");

		await vehicle.SaveAsync();

		await store.Received(1).SaveAsync(Arg.Is<VehicleDetails>(details => details.Make == "renault" && details.Model == "Clio" && details.Year == 2019 && details.Fuel == FuelType.Petrol && details.EuroNorm == EuroNorm.Euro6 && details.Charging == null && details.Plate == "1ABC234"), Arg.Any<CancellationToken>());
		toast.Message.Should().Be("Vehicle saved.");
		vehicle.IsOpen.Should().BeFalse();
		vehicle.FormError.Should().BeEmpty();
		vehicle.HasVehicle.Should().BeTrue();
		vehicle.SummaryText.Should().Be("Renault Clio · 2019");
	}

	/// <summary>
	/// Verifies that an electric vehicle is saved with its charging details.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_ElectricCar_ShouldSendTheChargingDetails()
	{
		var (vehicle, store, _) = Arrange();
		vehicle.Open();
		FillPetrol(vehicle);
		vehicle.SelectFuel(FuelType.Electric);
		vehicle.SetConnectors([ChargingConnector.Ccs, ChargingConnector.Type2]);
		vehicle.BatteryKwh = 60;
		vehicle.RangeKm = 400;

		await vehicle.SaveAsync();

		await store.Received(1).SaveAsync(Arg.Is<VehicleDetails>(details => details.Charging != null && Math.Abs(details.Charging.BatteryKwh!.Value - 60) < 0.001 && details.Charging.RangeKm == 400 && details.Charging.Connectors.SequenceEqual(new[] { ChargingConnector.Type2, ChargingConnector.Ccs })), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a rule of the domain that the values break is shown next to the form, with no toast, and the dialog stays open.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_DomainRefuses_ShouldShowItsMessageAndStayOpen()
	{
		var (vehicle, store, toast) = Arrange();
		store.SaveAsync(Arg.Any<VehicleDetails>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(VehicleErrors.MakeUnknown));
		vehicle.Open();
		vehicle.Year = 2019;

		await vehicle.SaveAsync();

		vehicle.FormError.Should().Be(VehicleErrors.MakeUnknown.Message);
		vehicle.IsOpen.Should().BeTrue();
		toast.IsVisible.Should().BeFalse();
		vehicle.HasVehicle.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an empty year shows "Enter the model year." and writes nothing, and that the dialog stays open.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_EmptyYear_ShouldAskForTheYear()
	{
		var (vehicle, store, _) = Arrange();
		vehicle.Open();
		FillPetrol(vehicle);
		vehicle.Year = null;

		await vehicle.SaveAsync();

		vehicle.FormError.Should().Be("Enter the model year.");
		await store.DidNotReceive().SaveAsync(Arg.Any<VehicleDetails>(), Arg.Any<CancellationToken>());
		vehicle.IsOpen.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a year outside the range goes to the domain, which answers with its range message.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_YearOutOfRange_ShouldShowTheTextOfTheCode()
	{
		var (vehicle, store, _) = Arrange();
		store.SaveAsync(Arg.Any<VehicleDetails>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(VehicleErrors.YearOutOfRange(2027)));
		vehicle.Open();
		FillPetrol(vehicle);
		vehicle.Year = 1900;

		await vehicle.SaveAsync();

		vehicle.FormError.Should().Be("The model year is 1950 or later, and not in the future.");
	}

	/// <summary>
	/// Verifies that a hydrogen vehicle has no emission standard either: it is hidden and reset to unknown, while a flex fuel vehicle keeps it.
	/// </summary>
	/// <param name="fuel">The fuel.</param>
	/// <param name="shown">Whether the emission standard is asked.</param>
	[Theory]
	[InlineData(FuelType.Hydrogen, false)]
	[InlineData(FuelType.FlexFuel, true)]
	public void SelectFuel_HydrogenOrFlexFuel_ShouldHideTheEuroNormOnlyForHydrogen(FuelType fuel, bool shown)
	{
		var (vehicle, _, _) = Arrange();
		vehicle.EuroNorm = EuroNorm.Euro6;

		vehicle.SelectFuel(fuel);

		vehicle.ShowsEuroNorm.Should().Be(shown);
		vehicle.EuroNorm.Should().Be(shown ? EuroNorm.Euro6 : EuroNorm.Unknown);
	}

	/// <summary>
	/// Verifies that an electric vehicle has no emission standard: it is hidden, reset to unknown on the switch, and saved as unknown.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SelectFuel_Electric_ShouldResetAndHideTheEuroNorm()
	{
		var (vehicle, store, _) = Arrange();
		vehicle.Open();
		FillPetrol(vehicle);
		vehicle.ShowsEuroNorm.Should().BeTrue();

		vehicle.SelectFuel(FuelType.Electric);
		await vehicle.SaveAsync();

		vehicle.ShowsEuroNorm.Should().BeFalse();
		vehicle.EuroNorm.Should().Be(EuroNorm.Unknown);
		await store.Received(1).SaveAsync(Arg.Is<VehicleDetails>(details => details.EuroNorm == EuroNorm.Unknown), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a plug-in hybrid keeps its emission standard.
	/// </summary>
	[Fact]
	public void SelectFuel_PlugInHybrid_ShouldKeepTheEuroNorm()
	{
		var (vehicle, _, _) = Arrange();
		vehicle.EuroNorm = EuroNorm.Euro6;

		vehicle.SelectFuel(FuelType.PlugInHybrid);

		vehicle.ShowsEuroNorm.Should().BeTrue();
		vehicle.EuroNorm.Should().Be(EuroNorm.Euro6);
	}

	/// <summary>
	/// Verifies that a refused write is shown as a general text and the dialog stays open.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_DatabaseRefuses_ShouldShowTheGeneralText()
	{
		var (vehicle, store, toast) = Arrange();
		store.SaveAsync(Arg.Any<VehicleDetails>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db"));
		vehicle.Open();
		vehicle.Year = 2019;

		await vehicle.SaveAsync();

		vehicle.FormError.Should().Be(VehicleViewModel.SaveFailedText);
		vehicle.IsOpen.Should().BeTrue();
		toast.IsVisible.Should().BeFalse();
		vehicle.IsBusy.Should().BeFalse();
	}
	#endregion

	#region Remove Tests
	/// <summary>
	/// Verifies that a removal removes the vehicle, shows the toast, closes the dialog and the menu reads "Not set".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Remove_VehicleSaved_ShouldRemoveToastAndClose()
	{
		var (vehicle, store, toast) = Arrange(Electric);
		await vehicle.LoadAsync();
		vehicle.Open();

		await vehicle.RemoveAsync();

		await store.Received(1).RemoveAsync(Arg.Any<CancellationToken>());
		toast.Message.Should().Be("Vehicle removed.");
		vehicle.IsOpen.Should().BeFalse();
		vehicle.HasVehicle.Should().BeFalse();
		vehicle.SummaryText.Should().Be("Not set");
	}

	/// <summary>
	/// Verifies that nothing is removed while no vehicle is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Remove_NothingSaved_ShouldDoNothing()
	{
		var (vehicle, store, toast) = Arrange();
		vehicle.Open();

		await vehicle.RemoveAsync();

		await store.DidNotReceive().RemoveAsync(Arg.Any<CancellationToken>());
		toast.IsVisible.Should().BeFalse();
		vehicle.IsOpen.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a refused removal is shown as a general text and the vehicle stays.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Remove_DatabaseRefuses_ShouldShowTheGeneralText()
	{
		var (vehicle, store, _) = Arrange(Electric);
		store.RemoveAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db"));
		await vehicle.LoadAsync();
		vehicle.Open();

		await vehicle.RemoveAsync();

		vehicle.FormError.Should().Be(VehicleViewModel.RemoveFailedText);
		vehicle.HasVehicle.Should().BeTrue();
	}
	#endregion

	#region Event Tests
	/// <summary>
	/// Verifies that opening, closing and saving raise Changed, so that the menu and the dialog render again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Changed_OpenCloseAndSave_ShouldBeRaised()
	{
		var (vehicle, _, _) = Arrange();
		var raised = 0;
		vehicle.Changed += (_, _) => raised++;

		vehicle.Open();
		var afterOpen = raised;
		vehicle.Close();
		var afterClose = raised;
		vehicle.Open();
		FillPetrol(vehicle);
		await vehicle.SaveAsync();

		afterOpen.Should().Be(1);
		afterClose.Should().Be(2);
		raised.Should().BeGreaterThan(afterClose);
	}

	/// <summary>
	/// Verifies that opening twice and closing a closed dialog do nothing.
	/// </summary>
	[Fact]
	public void OpenAndClose_Repeated_ShouldDoNothingTheSecondTime()
	{
		var (vehicle, _, _) = Arrange();
		var raised = 0;
		vehicle.Changed += (_, _) => raised++;

		vehicle.Close();
		vehicle.Open();
		vehicle.Open();

		raised.Should().Be(1);
	}
	#endregion

	#region Argument Tests
	/// <summary>
	/// Verifies that the constructor rejects a missing argument.
	/// </summary>
	[Fact]
	public void Constructor_NullArguments_ShouldThrowArgumentNullException()
	{
		var store = Substitute.For<IVehicleStore>();
		var referenceData = Substitute.For<IReferenceData>();
		var models = NoModels();
		var clock = new FakeTimeProvider();
		var toast = new ToastViewModel(clock);

		var noStore = () => new VehicleViewModel(null!, referenceData, models, toast, clock); // null on purpose: proves the guard clause rejects it
		var noReferenceData = () => new VehicleViewModel(store, null!, models, toast, clock); // null on purpose: proves the guard clause rejects it
		var noModels = () => new VehicleViewModel(store, referenceData, null!, toast, clock); // null on purpose: proves the guard clause rejects it
		var noToast = () => new VehicleViewModel(store, referenceData, models, null!, clock); // null on purpose: proves the guard clause rejects it
		var noClock = () => new VehicleViewModel(store, referenceData, models, toast, null!); // null on purpose: proves the guard clause rejects it

		noStore.Should().Throw<ArgumentNullException>();
		noReferenceData.Should().Throw<ArgumentNullException>();
		noModels.Should().Throw<ArgumentNullException>();
		noToast.Should().Throw<ArgumentNullException>();
		noClock.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
