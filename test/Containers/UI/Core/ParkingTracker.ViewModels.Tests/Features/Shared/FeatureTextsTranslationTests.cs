using System.Globalization;
using System.Resources;
using ParkingTracker.Application.Resources;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Tests.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the feature texts of the phone (ADR-0044, step 6): a representative text of each text file reads in French
///              and Dutch with its arguments filled, and <see cref="ResourceText"/> fills the placeholders of a template. The texts are read
///              for an explicit culture, so that no test changes the culture of the thread.
/// </summary>
public sealed class FeatureTextsTranslationTests
{
	#region Translation Tests
	/// <summary>
	/// Verifies that a text of the spot check, with an argument, is written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData("fr", "Heures payantes : 09:00-19:00")]
	[InlineData("nl", "Betaaltijden: 09:00-19:00")]
	public void SpotCheckTexts_UntilPaidHours_ShouldBeWrittenInTheLanguage(string language, string expected)
	{
		Render(SpotCheckTexts.ResourceManager, nameof(SpotCheckTexts.UntilPaidHours), language, "09:00-19:00").Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a text of the Car tab, with an argument, is written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData("fr", "Voiture, 28 minutes restantes")]
	[InlineData("nl", "Auto, nog 28 minutes")]
	public void CarTabTexts_TabCarLeft_ShouldBeWrittenInTheLanguage(string language, string expected)
	{
		Render(CarTabTexts.ResourceManager, nameof(CarTabTexts.TabCarLeft), language, "28 minutes").Should().Be(expected);
	}

	/// <summary>
	/// Verifies that the question of the choice of the parking space is written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="question">The expected question.</param>
	[Theory]
	[InlineData("fr", "Sur quelle place se trouve votre voiture ?")]
	[InlineData("nl", "Op welke plaats staat je auto?")]
	public void CarTabTexts_SpaceChoiceTitle_ShouldBeWrittenInTheLanguage(string language, string question)
	{
		Render(CarTabTexts.ResourceManager, nameof(CarTabTexts.SpaceChoiceTitle), language).Should().Be(question);
	}

	/// <summary>
	/// Verifies that the title of the Places tab and a text of its picker are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="title">The expected title of the tab.</param>
	/// <param name="refusal">The expected refusal of a place outside Brussels, for a home.</param>
	[Theory]
	[InlineData("fr", "Vos lieux", "Domicile doit se trouver dans la Région de Bruxelles-Capitale.")]
	[InlineData("nl", "Je plaatsen", "Thuis moet in het Brussels Hoofdstedelijk Gewest liggen.")]
	public void PlacesTexts_TitleAndRefusal_ShouldBeWrittenInTheLanguage(string language, string title, string refusal)
	{
		Render(PlacesTexts.ResourceManager, nameof(PlacesTexts.YourPlaces), language).Should().Be(title);
		var home = Render(PlacesTexts.ResourceManager, nameof(PlacesTexts.PlaceNameHome), language);
		Render(PlacesTexts.ResourceManager, nameof(PlacesTexts.OutsideBrussels), language, home).Should().Be(refusal);
	}

	/// <summary>
	/// Verifies that the legend and the status line of the map layers are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="legend">The expected legend label of the red zone.</param>
	/// <param name="status">The expected status line.</param>
	[Theory]
	[InlineData("fr", "Zone rouge", "Où votre carte fonctionne + places de stationnement · mis à jour 14:05")]
	[InlineData("nl", "Rode zone", "Waar je kaart werkt + parkeerplaatsen · bijgewerkt 14:05")]
	public void MapTexts_LegendAndStatus_ShouldBeWrittenInTheLanguage(string language, string legend, string status)
	{
		Render(MapTexts.ResourceManager, nameof(MapTexts.LegendRedZone), language).Should().Be(legend);
		Render(MapTexts.ResourceManager, nameof(MapTexts.StatusCardWorksSpaces), language, "14:05").Should().Be(status);
	}

	/// <summary>
	/// Verifies that the card line and the scan status of the card form are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="expires">The expected warning of a card that expires in 12 days.</param>
	/// <param name="filled">The expected status after a scan that found the number.</param>
	[Theory]
	[InlineData("fr", "Expire dans 12 jour(s)", "Rempli : numéro. Vérifiez bien.")]
	[InlineData("nl", "Verloopt over 12 dag(en)", "Ingevuld: nummer. Controleer alles goed.")]
	public void CardTexts_ExpiryAndScanStatus_ShouldBeWrittenInTheLanguage(string language, string expires, string filled)
	{
		Render(CardTexts.ResourceManager, nameof(CardTexts.ExpiresInDays), language, 12).Should().Be(expires);
		var field = Render(CardTexts.ResourceManager, nameof(CardTexts.FieldNumber), language);
		Render(CardTexts.ResourceManager, nameof(CardTexts.ScanFilled), language, field).Should().Be(filled);
	}

	/// <summary>
	/// Verifies that a message and a fuel of the vehicle form are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="saved">The expected message after a save.</param>
	/// <param name="fuel">The expected name of the electric fuel.</param>
	[Theory]
	[InlineData("fr", "Véhicule enregistré.", "Électrique")]
	[InlineData("nl", "Voertuig bewaard.", "Elektrisch")]
	public void VehicleTexts_SavedAndFuel_ShouldBeWrittenInTheLanguage(string language, string saved, string fuel)
	{
		Render(VehicleTexts.ResourceManager, nameof(VehicleTexts.Saved), language).Should().Be(saved);
		Render(VehicleTexts.ResourceManager, nameof(VehicleTexts.FuelElectric), language).Should().Be(fuel);
	}

	/// <summary>
	/// Verifies that the step indicator and the title of the Welcome step are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="step">The expected accessible name of the second of three steps.</param>
	/// <param name="title">The expected title of the Welcome step.</param>
	[Theory]
	[InlineData("fr", "Étape 2 sur 3", "Stationnez gratuitement avec votre carte riverain")]
	[InlineData("nl", "Stap 2 van 3", "Parkeer gratis met je bewonerskaart")]
	public void WelcomeTexts_StepAndTitle_ShouldBeWrittenInTheLanguage(string language, string step, string title)
	{
		Render(WelcomeTexts.ResourceManager, nameof(WelcomeTexts.StepOfCount), language, 2, 3).Should().Be(step);
		Render(WelcomeTexts.ResourceManager, nameof(WelcomeTexts.WelcomeTitle), language).Should().Be(title);
	}

	/// <summary>
	/// Verifies that the reasons of a failed card scan of the Application are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="cancelled">The expected reason of a scan left without a photo.</param>
	[Theory]
	[InlineData("fr", "Aucune photo n’a été prise.")]
	[InlineData("nl", "Er is geen foto genomen.")]
	public void CardScanReasonTexts_Cancelled_ShouldBeWrittenInTheLanguage(string language, string cancelled)
	{
		Render(CardScanReasonTexts.ResourceManager, nameof(CardScanReasonTexts.ScanCancelled), language).Should().Be(cancelled);
	}

	/// <summary>
	/// Verifies that the sign-out button of the Account tab is written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="signOut">The expected sign-out button.</param>
	[Theory]
	[InlineData("fr", "Se déconnecter")]
	[InlineData("nl", "Afmelden")]
	public void AccountTexts_SignOut_ShouldBeWrittenInTheLanguage(string language, string signOut)
	{
		Render(AccountTexts.ResourceManager, nameof(AccountTexts.SignOut), language).Should().Be(signOut);
	}

	/// <summary>
	/// Verifies that the delete warning and the notifications row of the Account tab are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="note">The expected delete warning.</param>
	/// <param name="subtitle">The expected line under the notifications row.</param>
	[Theory]
	[InlineData("fr", "Cela supprime votre compte sur le serveur, retire ses données de ce téléphone et déconnecte ce téléphone.", "Alertes et rappels de stationnement")]
	[InlineData("nl", "Hiermee wordt je account op de server verwijderd, worden de gegevens ervan van deze telefoon gehaald en wordt deze telefoon afgemeld.", "Parkeermeldingen en herinneringen")]
	public void AccountTexts_DeleteNoteAndRows_ShouldBeWrittenInTheLanguage(string language, string note, string subtitle)
	{
		Render(AccountTexts.ResourceManager, nameof(AccountTexts.DeleteNote), language).Should().Be(note);
		Render(AccountTexts.ResourceManager, nameof(AccountTexts.NotificationsSubtitle), language).Should().Be(subtitle);
	}

	/// <summary>
	/// Verifies that the sign-in button and a sign-in failure are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="button">The expected label of the sign-in button.</param>
	/// <param name="refused">The expected failure when the server refused.</param>
	[Theory]
	[InlineData("fr", "Continuer avec Google", "Le serveur a refusé la connexion. Réessayez.")]
	[InlineData("nl", "Doorgaan met Google", "De server heeft het aanmelden geweigerd. Probeer opnieuw.")]
	public void SignInTexts_ButtonAndFailure_ShouldBeWrittenInTheLanguage(string language, string button, string refused)
	{
		Render(SignInTexts.ResourceManager, nameof(SignInTexts.ContinueWithGoogle), language).Should().Be(button);
		Render(SignInTexts.ResourceManager, nameof(SignInTexts.Refused), language).Should().Be(refused);
	}

	/// <summary>
	/// Verifies that the appearance choices are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="follow">The expected choice that follows the phone.</param>
	/// <param name="dark">The expected dark choice.</param>
	[Theory]
	[InlineData("fr", "Suivre le téléphone", "Sombre")]
	[InlineData("nl", "Telefooninstelling volgen", "Donker")]
	public void AppearanceTexts_Choices_ShouldBeWrittenInTheLanguage(string language, string follow, string dark)
	{
		Render(AppearanceTexts.ResourceManager, nameof(AppearanceTexts.FollowPhone), language).Should().Be(follow);
		Render(AppearanceTexts.ResourceManager, nameof(AppearanceTexts.Dark), language).Should().Be(dark);
	}

	/// <summary>
	/// Verifies that the title of the navigation app sheet is written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="title">The expected title.</param>
	[Theory]
	[InlineData("fr", "Application de navigation")]
	[InlineData("nl", "Navigatie-app")]
	public void NavigationAppTexts_Title_ShouldBeWrittenInTheLanguage(string language, string title)
	{
		Render(NavigationAppTexts.ResourceManager, nameof(NavigationAppTexts.Title), language).Should().Be(title);
	}

	/// <summary>
	/// Verifies that the tab labels and the back button are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="here">The expected label of the Here tab.</param>
	/// <param name="back">The expected name of the back button.</param>
	[Theory]
	[InlineData("fr", "Ici", "Retour")]
	[InlineData("nl", "Hier", "Terug")]
	public void ShellTexts_TabsAndBack_ShouldBeWrittenInTheLanguage(string language, string here, string back)
	{
		Render(ShellTexts.ResourceManager, nameof(ShellTexts.TabHere), language).Should().Be(here);
		Render(ShellTexts.ResourceManager, nameof(ShellTexts.Back), language).Should().Be(back);
	}

	/// <summary>
	/// Verifies that the label of an unnamed address match is written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="label">The expected label.</param>
	[Theory]
	[InlineData("fr", "Lieu sans nom")]
	[InlineData("nl", "Naamloze plaats")]
	public void AddressSearchTexts_UnnamedPlace_ShouldBeWrittenInTheLanguage(string language, string label)
	{
		Render(AddressSearchTexts.ResourceManager, nameof(AddressSearchTexts.UnnamedPlace), language).Should().Be(label);
	}

	/// <summary>
	/// Verifies that the title and the button of the update screen are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="title">The expected title.</param>
	/// <param name="button">The expected button.</param>
	[Theory]
	[InlineData("fr", "Mettez à jour pour bien vous garer", "Obtenir la mise à jour")]
	[InlineData("nl", "Update om goed te blijven parkeren", "Update downloaden")]
	public void UpdateRequiredTexts_TitleAndButton_ShouldBeWrittenInTheLanguage(string language, string title, string button)
	{
		Render(UpdateRequiredTexts.ResourceManager, nameof(UpdateRequiredTexts.Title), language).Should().Be(title);
		Render(UpdateRequiredTexts.ResourceManager, nameof(UpdateRequiredTexts.Button), language).Should().Be(button);
	}

	/// <summary>
	/// Verifies that the location permission lines are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="always">The expected line when location is allowed all the time.</param>
	/// <param name="toast">The expected toast.</param>
	[Theory]
	[InlineData("fr", "✓ Localisation autorisée en permanence.", "Autorisez la localisation, puis choisissez « Tout le temps » à l’étape suivante")]
	[InlineData("nl", "✓ Locatie altijd toegestaan.", "Sta locatie toe en kies in de volgende stap “Altijd”")]
	public void LocationPermissionTexts_AllowedAlways_ShouldBeWrittenInTheLanguage(string language, string always, string toast)
	{
		Render(LocationPermissionTexts.ResourceManager, nameof(LocationPermissionTexts.AllowedAlways), language).Should().Be(always);
		Render(LocationPermissionTexts.ResourceManager, nameof(LocationPermissionTexts.AllowThenAlways), language).Should().Be(toast);
	}

	/// <summary>
	/// Verifies that the message of a session that another sign-in replaced is written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="expected">The expected message.</param>
	[Theory]
	[InlineData("fr", "Le compte a changé pendant l’opération. Réessayez.")]
	[InlineData("nl", "Het account is intussen gewijzigd. Probeer opnieuw.")]
	public void AccountErrorTexts_SessionChanged_ShouldBeWrittenInTheLanguage(string language, string expected)
	{
		Render(AccountErrorTexts.ResourceManager, nameof(AccountErrorTexts.SessionChanged), language).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that the messages of the Application account errors are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="network">The expected message when the server could not be reached.</param>
	/// <param name="refused">The expected message when the server refused the request.</param>
	[Theory]
	[InlineData("fr", "Le serveur n’a pas pu être joint. Vérifiez votre connexion et réessayez.", "Le serveur a refusé la demande. Réessayez.")]
	[InlineData("nl", "De server kon niet worden bereikt. Controleer je verbinding en probeer opnieuw.", "De server heeft het verzoek geweigerd. Probeer opnieuw.")]
	public void AccountErrorTexts_NetworkAndRefused_ShouldBeWrittenInTheLanguage(string language, string network, string refused)
	{
		Render(AccountErrorTexts.ResourceManager, nameof(AccountErrorTexts.Network), language).Should().Be(network);
		Render(AccountErrorTexts.ResourceManager, nameof(AccountErrorTexts.Refused), language).Should().Be(refused);
	}

	/// <summary>
	/// Verifies that the messages of unreadable saved data are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="card">The expected message for the card.</param>
	/// <param name="places">The expected message for the places.</param>
	[Theory]
	[InlineData("fr", "Votre carte enregistrée n’a pas pu être lue. Veuillez la saisir à nouveau.", "Vos lieux enregistrés n’ont pas pu être lus. Veuillez les définir à nouveau.")]
	[InlineData("nl", "Je opgeslagen kaart kon niet worden gelezen. Voer ze opnieuw in.", "Je opgeslagen plaatsen konden niet worden gelezen. Stel ze opnieuw in.")]
	public void SavedDataTexts_CardAndPlaces_ShouldBeWrittenInTheLanguage(string language, string card, string places)
	{
		Render(SavedDataTexts.ResourceManager, nameof(SavedDataTexts.CardUnreadable), language).Should().Be(card);
		Render(SavedDataTexts.ResourceManager, nameof(SavedDataTexts.PlacesUnreadable), language).Should().Be(places);
	}

	/// <summary>
	/// Verifies that the nearest free spot suggestion of the parked-car alert is written in French and Dutch with its arguments filled.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="expected">The expected suggestion.</param>
	[Theory]
	[InlineData("fr", "Place gratuite la plus proche pour vous : Rue X 12-20, 150 m.")]
	[InlineData("nl", "Dichtstbijzijnde gratis plek voor jou: Rue X 12-20, 150 m.")]
	public void DecisionTexts_NearestFreeSpot_ShouldBeWrittenInTheLanguage(string language, string expected)
	{
		Render(DecisionTexts.ResourceManager, nameof(DecisionTexts.NearestFreeSpot), language, "Rue X 12-20", 150).Should().Be(expected);
	}
	#endregion

	#region Format Tests
	/// <summary>
	/// Verifies that <see cref="ResourceText.Format"/> fills the numbered placeholders of a template.
	/// </summary>
	[Fact]
	public void Format_Template_ShouldFillThePlaceholders()
	{
		ResourceText.Format("{1} before {0}", "b", "a").Should().Be("a before b");
	}

	/// <summary>
	/// Verifies that a template that is not a valid composite format is refused.
	/// </summary>
	[Fact]
	public void Format_InvalidTemplate_ShouldThrowFormatException()
	{
		var act = () => ResourceText.Format("{0", "a");

		act.Should().Throw<FormatException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads a text of a file for a language and fills its placeholders.
	/// </summary>
	/// <param name="manager">The resource manager of the file.</param>
	/// <param name="key">The key of the text.</param>
	/// <param name="language">The language code.</param>
	/// <param name="arguments">The values for the placeholders.</param>
	/// <returns>The text.</returns>
	private static string Render(ResourceManager manager, string key, string language, params object[] arguments)
	{
		var culture = CultureInfo.GetCultureInfo(language);
		var template = manager.GetString(key, culture);
		template.Should().NotBeNull($"'{key}' must have a text in '{language}'");
		return string.Format(culture, template, arguments);
	}
	#endregion
}
