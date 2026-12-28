using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.Domain.Features.LowEmissionZones.Services;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.Aggregates;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Charging;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Makes;
using ParkingTracker.ViewModels.Features.Card;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.Vehicles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The My vehicle dialog (ADR-0031): the make, model, year, fuel, emission standard and plate of the one vehicle profile and,
///              only for an electric vehicle or a plug-in hybrid, its plugs, battery and range. Switching to another fuel clears the plug
///              fields, the plate is shown in capitals while it is typed, and a save goes through the domain: the first rule the values break is
///              shown next to the form and nothing is written. The makes it offers are the vehicle makes of the reference data that the
///              server publishes, with "Other" added last; the server checks the make again when the vehicle is saved. Once a make is
///              chosen, the car models of that make (ADR-0048) are offered as suggestions for the model field, the ones that were on the
///              road in the model year first; the model is still free text, so an unknown make, a failed read or a model that is not
///              listed leaves the user typing. A save or a removal shows a toast and closes the dialog. The text for the side
///              menu comes from the saved profile. The dialog is drawn by a <c>DialogBridge</c> through <see cref="IDialogViewModel"/>, so
///              this class never references Radzen. It also says, from the published rules and the Brussels day, whether the
///              vehicle may drive in the low-emission zone, for the form and for the saved vehicle.
/// </summary>
public sealed class VehicleViewModel : ViewModelBase, IDialogViewModel
{
	#region Constants
	/// <summary>
	/// The earliest model year, from the domain.
	/// </summary>
	public const int MinimumYear = Vehicle.EarliestYear;
	#endregion

	#region Fields
	/// <summary>
	/// Port to the saved vehicle.
	/// </summary>
	private readonly IVehicleStore store;

	/// <summary>
	/// Port to the reference data, which holds the vehicle makes.
	/// </summary>
	private readonly IReferenceData referenceData;

	/// <summary>
	/// Port to the car models of a make.
	/// </summary>
	private readonly IVehicleModels vehicleModels;

	/// <summary>
	/// Shows the messages of the dialog.
	/// </summary>
	private readonly ToastViewModel toast;

	/// <summary>
	/// The clock that tells the current year, which bounds the model year.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The plugs ticked in the form.
	/// </summary>
	private readonly HashSet<ChargingConnector> connectors = [];

	/// <summary>
	/// The saved values, or <see langword="null"/> when no vehicle is saved.
	/// </summary>
	private VehicleDetails? saved;

	/// <summary>
	/// The vehicle makes of the reference data, or <see langword="null"/> while they were not read.
	/// </summary>
	private IReadOnlyList<VehicleMakeEntry>? publishedMakes;

	/// <summary>
	/// The published rules of the low-emission zone, or <see langword="null"/> while they were not read or are not published.
	/// </summary>
	private LowEmissionRules? lowEmissionRules;

	/// <summary>
	/// The car models of the make in the form, most registered first; empty while none were read or the make has none.
	/// </summary>
	private IReadOnlyList<VehicleModelOption> modelsOfMake = [];

	/// <summary>
	/// The make whose models are in <see cref="modelsOfMake"/>, or empty when none were read.
	/// </summary>
	private string modelsMake = string.Empty;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleViewModel"/> class; the saved vehicle is read by <see cref="LoadAsync"/>.
	/// </summary>
	/// <param name="store">Port to the saved vehicle.</param>
	/// <param name="referenceData">Port to the reference data, which holds the vehicle makes.</param>
	/// <param name="vehicleModels">Port to the car models of a make.</param>
	/// <param name="toast">Shows the messages of the dialog.</param>
	/// <param name="clock">The clock that tells the current year.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public VehicleViewModel(IVehicleStore store, IReferenceData referenceData, IVehicleModels vehicleModels, ToastViewModel toast, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(referenceData);
		ArgumentNullException.ThrowIfNull(vehicleModels);
		ArgumentNullException.ThrowIfNull(toast);
		ArgumentNullException.ThrowIfNull(clock);
		this.store = store;
		this.referenceData = referenceData;
		this.vehicleModels = vehicleModels;
		this.toast = toast;
		this.clock = clock;
		ClearForm();
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets what the side menu shows while no vehicle is saved.
	/// </summary>
	public static string NotSetText => VehicleTexts.NotSet;

	/// <summary>
	/// Gets the toast after a vehicle was saved.
	/// </summary>
	public static string SavedText => VehicleTexts.Saved;

	/// <summary>
	/// Gets the toast after the vehicle was removed.
	/// </summary>
	public static string RemovedText => VehicleTexts.Removed;

	/// <summary>
	/// Gets what the user is told when the saved vehicle could not be read for a reason other than unreadable data.
	/// </summary>
	public static string ReadFailedText => VehicleTexts.ReadFailed;

	/// <summary>
	/// Gets what the form shows when the model year was left empty; a year outside the range gets the message of the domain instead.
	/// </summary>
	public static string YearMissingText => VehicleTexts.YearMissing;

	/// <summary>
	/// Gets what the form shows when the database refused the save.
	/// </summary>
	public static string SaveFailedText => VehicleTexts.SaveFailed;

	/// <summary>
	/// Gets what the form shows when the database refused the removal.
	/// </summary>
	public static string RemoveFailedText => VehicleTexts.RemoveFailed;

	/// <summary>
	/// Gets the credit for the source of the suggestions, which the form shows while it suggests models.
	/// </summary>
	public static string ModelSourceText => VehicleTexts.ModelSource;

	/// <inheritdoc />
	public bool IsOpen { get; private set; }

	/// <summary>
	/// Gets a value indicating whether a save or a removal is running, so that a second tap does nothing.
	/// </summary>
	public bool IsBusy { get; private set; }

	/// <summary>
	/// Gets a value indicating whether a vehicle is saved, so that the dialog offers to remove it.
	/// </summary>
	public bool HasVehicle => saved is not null;

	/// <summary>
	/// Gets or sets the code of the make, one of <see cref="Makes"/>; empty until the user picks one.
	/// </summary>
	public string Make { get; set; } = string.Empty;

	/// <summary>
	/// Gets the makes the form lists: the published makes, then "Other" last in the language of the screen; only "Other" while the
	/// reference data was not read.
	/// </summary>
	public IReadOnlyList<VehicleOption<string>> Makes => VehicleOptions.MakesOf(publishedMakes ?? []);

	/// <summary>
	/// Gets or sets the model as typed or picked.
	/// </summary>
	public string Model { get; set; } = string.Empty;

	/// <summary>
	/// Gets the names of the car models the form suggests for the make: the models that were registered in the model year first, then the
	/// others, each group with the most registered first; all of them while the year is empty. Empty while no make with models is chosen.
	/// </summary>
	public IReadOnlyList<string> ModelSuggestions => Year is int year
		? [.. modelsOfMake.Where(model => model.Covers(year)).Concat(modelsOfMake.Where(model => !model.Covers(year))).Select(model => model.Name)]
		: [.. modelsOfMake.Select(model => model.Name)];

	/// <summary>
	/// Gets or sets the model year, or <see langword="null"/> while it is empty.
	/// </summary>
	public int? Year { get; set; }

	/// <summary>
	/// Gets what the vehicle runs on; change it with <see cref="SelectFuel"/>.
	/// </summary>
	public FuelType Fuel { get; private set; }

	/// <summary>
	/// Gets or sets the emission standard.
	/// </summary>
	public EuroNorm EuroNorm { get; set; }

	/// <summary>
	/// Gets the plugs ticked in the form, in ascending order; change them with <see cref="SetConnectors"/>.
	/// </summary>
	public IReadOnlyList<ChargingConnector> Connectors => [.. connectors.Order()];

	/// <summary>
	/// Gets or sets the usable battery in kWh, or <see langword="null"/> while it is empty.
	/// </summary>
	public double? BatteryKwh { get; set; }

	/// <summary>
	/// Gets or sets the range on a full battery in kilometres, or <see langword="null"/> while it is empty.
	/// </summary>
	public int? RangeKm { get; set; }

	/// <summary>
	/// Gets the plate as typed, in capitals; change it with <see cref="SetPlate"/>.
	/// </summary>
	public string Plate { get; private set; } = string.Empty;

	/// <summary>
	/// Gets the first rule the values broke on the last save, in words for the user; empty when there is none.
	/// </summary>
	public string FormError { get; private set; } = string.Empty;

	/// <summary>
	/// Gets a value indicating whether the plugs, the battery and the range are shown: only for an electric vehicle or a plug-in hybrid.
	/// </summary>
	public bool ShowsChargingFields => Fuel is FuelType.Electric or FuelType.PlugInHybrid;

	/// <summary>
	/// Gets a value indicating whether the emission standard is asked: an electric or a hydrogen vehicle has none.
	/// </summary>
	public bool ShowsEuroNorm => Fuel is not (FuelType.Electric or FuelType.Hydrogen);

	/// <summary>
	/// Gets what the low-emission zone check says about the values in the form, today in Brussels.
	/// </summary>
	public LowEmissionAccess LowEmissionAccess => AccessOf(Fuel, ShowsEuroNorm ? EuroNorm : EuroNorm.Unknown);

	/// <summary>
	/// Gets the sentence of the form about the low-emission zone.
	/// </summary>
	public string LowEmissionText => LowEmissionZoneText.Sentence(LowEmissionAccess);

	/// <summary>
	/// Gets the line with the day the rules were read, or an empty text while the rules are not available.
	/// </summary>
	public string LowEmissionRulesText => LowEmissionZoneText.RulesOf(LowEmissionAccess);

	/// <summary>
	/// Gets the short state of the saved vehicle for the Account row, or <see langword="null"/> when no vehicle is saved.
	/// </summary>
	public string? LowEmissionRowText => saved is null ? null : LowEmissionZoneText.Row(AccessOf(saved.Fuel, saved.EuroNorm));

	/// <summary>
	/// Gets the tone of <see cref="LowEmissionRowText"/>, or <see langword="null"/> when no vehicle is saved.
	/// </summary>
	public string? LowEmissionRowTone => saved is null ? null : LowEmissionZoneText.Tone(AccessOf(saved.Fuel, saved.EuroNorm));

	/// <summary>
	/// Gets the latest model year: the year after the current one, as the domain allows.
	/// </summary>
	public int MaximumYear => clock.GetLocalNow().Year + 1;

	/// <summary>
	/// Gets the text under the vehicle row of the Account tab: make, model and year, or <see cref="NotSetText"/>.
	/// </summary>
	public string SummaryText => saved is null ? NotSetText : SummaryOf(saved);
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the saved vehicle. Call it when the screen starts.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when the vehicle was read or the user was told that it cannot be.</returns>
	public async Task LoadAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			saved = await store.GetAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (InvalidOperationException failure)
		{
			// Covers SavedDataUnreadableException, whose message tells the user what to do, and a refused read of the database.
			saved = null;
			toast.Show(failure is SavedDataUnreadableException ? failure.Message : ReadFailedText);
		}

		_ = await ReadMakesAsync(cancellationToken).ConfigureAwait(false);
		NotifyChanged();
	}

	/// <summary>
	/// Reads the vehicle makes of the reference data when they were not read yet. When the reference data is unavailable the form
	/// shows the same message as the other lists of the reference data and lists only "Other"; the next call reads again.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when the makes were read or the reason they were not was shown.</returns>
	public async Task LoadMakesAsync(CancellationToken cancellationToken = default)
	{
		var read = await ReadMakesAsync(cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			FormError = ErrorCodeText.Of(read.Error);
		}

		await LoadModelsAsync(cancellationToken).ConfigureAwait(false);
		NotifyChanged();
	}

	/// <summary>
	/// Chooses a make and reads its car models for the suggestions of the model field. A make with no models, "Other", and a failed read
	/// leave the suggestions empty and the model field free text. The model already typed is kept.
	/// </summary>
	/// <param name="code">The code of the make the user picked, or <see langword="null"/> when the choice was emptied.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when the models were read and the form was redrawn.</returns>
	public async Task SelectMakeAsync(string? code, CancellationToken cancellationToken = default)
	{
		Make = code ?? string.Empty;
		await LoadModelsAsync(cancellationToken).ConfigureAwait(false);
		NotifyChanged();
	}

	/// <summary>
	/// Opens the dialog with the saved values, or with an empty form when no vehicle is saved.
	/// </summary>
	public void Open()
	{
		if (IsOpen)
		{
			return;
		}

		FormError = string.Empty;
		if (saved is null)
		{
			ClearForm();
		}
		else
		{
			FillForm(saved);
		}

		IsOpen = true;
		NotifyChanged();
	}

	/// <inheritdoc />
	public void Close()
	{
		if (!IsOpen)
		{
			return;
		}

		IsOpen = false;
		NotifyChanged();
	}

	/// <summary>
	/// Sets what the vehicle runs on; a fuel that does not plug in clears the plugs, the battery and the range, and an electric
	/// or hydrogen vehicle goes back to an unknown emission standard because it has none.
	/// </summary>
	/// <param name="fuel">The fuel the user picked.</param>
	public void SelectFuel(FuelType fuel)
	{
		Fuel = fuel;
		if (!ShowsChargingFields)
		{
			ClearCharging();
		}

		if (!ShowsEuroNorm)
		{
			EuroNorm = EuroNorm.Unknown;
		}

		NotifyChanged();
	}

	/// <summary>
	/// Sets the ticked plugs.
	/// </summary>
	/// <param name="chosen">The plugs that are ticked now; <see langword="null"/> when none is.</param>
	public void SetConnectors(IEnumerable<ChargingConnector>? chosen)
	{
		connectors.Clear();
		connectors.UnionWith(chosen ?? []);
	}

	/// <summary>
	/// Sets the plate as typed, written in capitals.
	/// </summary>
	/// <param name="typed">The text in the field, or <see langword="null"/>.</param>
	public void SetPlate(string? typed)
	{
		Plate = PlateInput.Normalise(typed);
	}

	/// <summary>
	/// Saves the vehicle through the domain. A broken rule is shown next to the form and nothing is written; a saved vehicle shows a
	/// toast and closes the dialog.
	/// </summary>
	/// <param name="cancellationToken">Cancels the save.</param>
	/// <returns>A task that completes when the vehicle was saved or the reason it was not was shown.</returns>
	public async Task SaveAsync(CancellationToken cancellationToken = default)
	{
		if (IsBusy)
		{
			return;
		}

		if (Year is null)
		{
			FormError = YearMissingText;
			NotifyChanged();
			return;
		}

		BeginWork();
		try
		{
			var details = ToDetails();
			var result = await store.SaveAsync(details, cancellationToken).ConfigureAwait(false);
			if (result.IsFailure)
			{
				FormError = ErrorCodeText.Of(result.Error);
				return;
			}

			saved = details;
			Finish(SavedText);
		}
		catch (InvalidOperationException)
		{
			FormError = SaveFailedText;
		}
		finally
		{
			EndWork();
		}
	}

	/// <summary>
	/// Removes the saved vehicle, shows a toast and closes the dialog; nothing happens while no vehicle is saved.
	/// </summary>
	/// <param name="cancellationToken">Cancels the removal.</param>
	/// <returns>A task that completes when the vehicle was removed or the reason it was not was shown.</returns>
	public async Task RemoveAsync(CancellationToken cancellationToken = default)
	{
		if (IsBusy || !HasVehicle)
		{
			return;
		}

		BeginWork();
		try
		{
			await store.RemoveAsync(cancellationToken).ConfigureAwait(false);
			saved = null;
			Finish(RemovedText);
		}
		catch (InvalidOperationException)
		{
			FormError = RemoveFailedText;
		}
		finally
		{
			EndWork();
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts a save or a removal: clears the last error and blocks a second one.
	/// </summary>
	private void BeginWork()
	{
		IsBusy = true;
		FormError = string.Empty;
		NotifyChanged();
	}

	/// <summary>
	/// Ends a save or a removal and draws the result.
	/// </summary>
	private void EndWork()
	{
		IsBusy = false;
		NotifyChanged();
	}

	/// <summary>
	/// Tells the user that the work succeeded and closes the dialog.
	/// </summary>
	/// <param name="message">The toast.</param>
	private void Finish(string message)
	{
		toast.Show(message);
		Close();
	}

	/// <summary>
	/// Builds the values of the form for the domain; only a vehicle that plugs in has charging details.
	/// </summary>
	/// <returns>The values as entered; the year is checked to be filled in before this runs.</returns>
	private VehicleDetails ToDetails()
	{
		var charging = ShowsChargingFields && (connectors.Count > 0 || BatteryKwh is not null || RangeKm is not null)
			? new ChargingDetails(Connectors, BatteryKwh, RangeKm)
			: null;
		return new VehicleDetails(Make, Model.Trim(), Year ?? 0, Fuel, ShowsEuroNorm ? EuroNorm : EuroNorm.Unknown, charging, Plate);
	}

	/// <summary>
	/// Puts the saved values in the form.
	/// </summary>
	/// <param name="details">The saved values.</param>
	private void FillForm(VehicleDetails details)
	{
		Make = details.Make;
		Model = details.Model ?? string.Empty;
		Year = details.Year;
		Fuel = details.Fuel;
		EuroNorm = details.EuroNorm;
		SetConnectors(details.Charging?.Connectors);
		BatteryKwh = details.Charging?.BatteryKwh;
		RangeKm = details.Charging?.RangeKm;
		SetPlate(details.Plate);
	}

	/// <summary>
	/// Empties the form for a new vehicle.
	/// </summary>
	private void ClearForm()
	{
		Make = string.Empty;
		Model = string.Empty;
		Year = null;
		Fuel = FuelType.Petrol;
		EuroNorm = EuroNorm.Unknown;
		Plate = string.Empty;
		ClearCharging();
	}

	/// <summary>
	/// Reads the vehicle makes of the reference data unless they were read already.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>Success, or the failure of the reference data, which leaves the list at "Other" only.</returns>
	private async Task<Result> ReadMakesAsync(CancellationToken cancellationToken)
	{
		if (publishedMakes is not null)
		{
			return Result.Success();
		}

		var data = await referenceData.GetReferenceDataAsync(cancellationToken).ConfigureAwait(false);
		if (data.IsFailure)
		{
			return Result.Failure(data.Error);
		}

		publishedMakes = data.Value.VehicleMakes;
		lowEmissionRules = data.Value.LowEmissionZone;
		return Result.Success();
	}

	/// <summary>
	/// Reads the car models of the make in the form, unless they were read already. A make that changed while the read was running is
	/// not overwritten by the late answer.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when the suggestions match the make.</returns>
	private async Task LoadModelsAsync(CancellationToken cancellationToken)
	{
		var wanted = Make;
		if (string.Equals(wanted, modelsMake, StringComparison.Ordinal))
		{
			return;
		}

		modelsOfMake = [];
		modelsMake = string.Empty;
		var models = await vehicleModels.GetModelsAsync(wanted, cancellationToken).ConfigureAwait(false);
		if (string.Equals(wanted, Make, StringComparison.Ordinal))
		{
			modelsOfMake = models;
			modelsMake = wanted;
		}
	}

	/// <summary>
	/// Empties the plugs, the battery and the range.
	/// </summary>
	private void ClearCharging()
	{
		connectors.Clear();
		BatteryKwh = null;
		RangeKm = null;
	}

	/// <summary>
	/// Checks a vehicle against the low-emission zone rules on today's day in Brussels.
	/// </summary>
	/// <param name="fuel">What the vehicle runs on.</param>
	/// <param name="euroNorm">The emission standard.</param>
	/// <returns>The answer of the check.</returns>
	private LowEmissionAccess AccessOf(FuelType fuel, EuroNorm euroNorm)
	{
		return LowEmissionZoneCheck.Decide(fuel, euroNorm, lowEmissionRules, BrusselsTime.At(clock.GetUtcNow()).Date);
	}

	/// <summary>
	/// Builds the menu text of a saved vehicle.
	/// </summary>
	/// <param name="details">The saved values.</param>
	/// <returns>"Make Model · Year"; the make is its listed name. While the makes were not read the make is left out rather than
	/// shown as a code; once they were read a code that is not listed shows as it is.</returns>
	private string SummaryOf(VehicleDetails details)
	{
		var make = publishedMakes is null
			? string.Empty
			: Makes.FirstOrDefault(listed => string.Equals(listed.Value, details.Make, StringComparison.Ordinal))?.Text ?? details.Make;
		return $"{make} {details.Model}".Trim() + " · " + details.Year;
	}
	#endregion
}
