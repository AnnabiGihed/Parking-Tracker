using ParkingTracker.Domain.Features.Vehicles.ValueObjects;

namespace ParkingTracker.Domain.Features.VehicleCatalogue.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Suggests the emission standard of a car from the year of its first registration, from the dates on which every new
///              registration had to meet a class. It is only a hint: the user confirms the class, because the low-emission zone
///              depends on the class shown on the registration certificate.
/// </summary>
public static class EuroNormHint
{
	#region Constants
	/// <summary>
	/// The first year in which every new registration had to meet Euro 6.
	/// </summary>
	private const int FirstEuro6Year = 2016;

	/// <summary>
	/// The first year in which every new registration had to meet Euro 5.
	/// </summary>
	private const int FirstEuro5Year = 2011;

	/// <summary>
	/// The year in which both classes were registered, depending on the month, so that no class can be told.
	/// </summary>
	private const int TransitionYear = 2015;
	#endregion

	#region Public Methods
	/// <summary>
	/// Gets the hint for the first registration year.
	/// </summary>
	/// <param name="year">The year of the first registration.</param>
	/// <returns>Euro 6 from 2016, Euro 5 for 2011 to 2014, and <see cref="EuroNorm.Unknown"/> for 2015 and for every earlier year.</returns>
	public static EuroNorm ForFirstRegistrationYear(int year)
	{
		return year switch
		{
			>= FirstEuro6Year => EuroNorm.Euro6,
			TransitionYear => EuroNorm.Unknown,
			>= FirstEuro5Year => EuroNorm.Euro5,
			_ => EuroNorm.Unknown,
		};
	}
	#endregion
}
