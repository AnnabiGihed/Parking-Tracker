namespace ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One car model the phone suggests for a make (ADR-0048): its name and the years in which the Dutch register saw it first and last.
///              The years let the form list the models that cover the year of the vehicle first.
/// </summary>
/// <param name="Name">The model as the register writes it, with the make removed from the front.</param>
/// <param name="FirstYear">The year of the first registration, or <see langword="null"/> when the register has no date.</param>
/// <param name="LastYear">The year of the last registration, or <see langword="null"/> when the register has no date.</param>
public sealed record VehicleModelOption(string Name, int? FirstYear, int? LastYear)
{
	#region Public Methods
	/// <summary>
	/// Tells whether the model was registered in a year. A year the register does not bound on one side is taken as open on that side, so a model
	/// without dates covers every year.
	/// </summary>
	/// <param name="year">The year, such as the model year of the vehicle.</param>
	/// <returns><see langword="true"/> when the year is not before the first year and not after the last year.</returns>
	public bool Covers(int year) => (FirstYear is null || year >= FirstYear) && (LastYear is null || year <= LastYear);
	#endregion
}
