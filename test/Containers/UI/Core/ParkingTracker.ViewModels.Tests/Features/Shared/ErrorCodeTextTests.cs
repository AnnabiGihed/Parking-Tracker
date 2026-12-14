using System.Globalization;
using System.Reflection;
using ParkingTracker.Application.Features.SpotDecisions.Services;
using ParkingTracker.Domain.Features.ResidentCards.Errors;
using ParkingTracker.Domain.Features.SavedPlaces.Errors;
using ParkingTracker.Domain.Features.Vehicles.Errors;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;
using ParkingTracker.ViewModels.Tests.Features.Language;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="ErrorCodeText"/>: a rule of the Domain is written from its code in each language, every error that the card and the vehicle forms can show has a text, a message that already comes from a resource file is kept, and a failure of a source never shows its English message (ADR-0044).
/// </summary>
[Collection(ProcessCulturesDefinition.Name)]
public sealed class ErrorCodeTextTests
{
	#region Code Tests
	/// <summary>
	/// Verifies that a rule of the Domain is written from its code in each language.
	/// </summary>
	/// <param name="language">The language of the phone.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData("en", "Pick the make from the list, or Other.")]
	[InlineData("fr", "Choisissez la marque dans la liste, ou Autre.")]
	[InlineData("nl", "Kies het merk uit de lijst, of Andere.")]
	public void Of_DomainRule_ShouldWriteTheTextOfTheCodeInTheLanguage(string language, string expected)
	{
		var text = InLanguage(language, () => ErrorCodeText.Of(VehicleErrors.MakeUnknown));

		text.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that every error that the card and the vehicle rules declare has a text, so that a form never falls back to a general text for a rule it knows.
	/// </summary>
	[Fact]
	public void Of_EveryDeclaredCardAndVehicleError_ShouldHaveATextOfItsOwn()
	{
		var declared = new[] { typeof(ResidentCardErrors), typeof(VehicleErrors), typeof(SavedPlacesErrors) }
			.SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.FieldType == typeof(Error)))
			.Select(field => ((Error)field.GetValue(null)!).Code)
			.Concat([ResidentCardErrors.MailleOutsideMunicipality("X").Code, ResidentCardErrors.LimNotListed("X").Code, VehicleErrors.YearOutOfRange(2027).Code, DecisionContextFactory.MunicipalityMissingCode])
			.ToList();

		declared.Should().OnlyContain(code => ErrorCodeTexts.ResourceManager.GetString(code, CultureInfo.InvariantCulture) != null);
	}

	/// <summary>
	/// Verifies that a refused place is written from its code in each language, without the maximum of the English message.
	/// </summary>
	/// <param name="language">The language of the phone.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData("en", "The name of the place is too long.")]
	[InlineData("fr", "Le nom du lieu est trop long.")]
	[InlineData("nl", "De naam van de plaats is te lang.")]
	public void Of_SavedPlaceRefusal_ShouldWriteTheTextOfTheCodeInTheLanguage(string language, string expected)
	{
		var text = InLanguage(language, () => ErrorCodeText.Of(SavedPlacesErrors.LabelTooLong));

		text.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a missing municipality never shows its English message, and that the unavailable reference data keeps its own localised one.
	/// </summary>
	[Fact]
	public void Of_MunicipalityMissing_ShouldNotShowItsEnglishMessage()
	{
		var missing = new Error(DecisionContextFactory.MunicipalityMissingCode, "The municipality 'X' is missing from the list.");
		var unavailable = new Error("ReferenceData.Unavailable", "Cannot load the lists right now.");

		InLanguage("fr", () => ErrorCodeText.Of(missing)).Should().Be("La commune ou le secteur de la carte ne figure pas dans les listes. Vérifiez la carte.");
		ErrorCodeText.Of(unavailable).Should().Be("Cannot load the lists right now.");
	}

	/// <summary>
	/// Verifies that a message that comes from a resource file of the Application layer is kept.
	/// </summary>
	[Fact]
	public void Of_AccountError_ShouldKeepItsLocalisedMessage()
	{
		ErrorCodeText.Of(new Error("Account.Network", "No connection.")).Should().Be("No connection.");
	}

	/// <summary>
	/// Verifies that a failure of a source or of the device shows a general text with the reason of its code, never its English message.
	/// </summary>
	/// <param name="language">The language of the phone.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData("en", "Something went wrong (timed out).")]
	[InlineData("fr", "Une erreur s'est produite (délai dépassé).")]
	[InlineData("nl", "Er is iets misgegaan (time-out).")]
	public void Of_FailureOfASource_ShouldNotShowItsMessage(string language, string expected)
	{
		var text = InLanguage(language, () => ErrorCodeText.Of(new Error("ParkingBrussels.Timeout", "parking.brussels timed out")));

		text.Should().Be(expected);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs a function with the user interface of the thread in a language.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <param name="function">The function.</param>
	/// <returns>What the function returned.</returns>
	private static string InLanguage(string language, Func<string> function)
	{
		var previous = CultureInfo.CurrentUICulture;
		CultureInfo.CurrentUICulture = new CultureInfo(language);
		try
		{
			return function();
		}
		finally
		{
			CultureInfo.CurrentUICulture = previous;
		}
	}
	#endregion
}
