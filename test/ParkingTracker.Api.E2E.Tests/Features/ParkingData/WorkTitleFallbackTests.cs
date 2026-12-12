using System.Globalization;
using ParkingTracker.ApiService.Features.ParkingData;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;

namespace ParkingTracker.Api.E2E.Tests.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the title of a roadworks site or event in the parking data answer: the stored title is kept, and an empty one is replaced by a title by kind in the language of the request, so that a phone without a fallback of its own never shows an empty title (ADR-0044, step 8). They live here because this is the only test project that references the API host.
/// </summary>
public sealed class WorkTitleFallbackTests
{
	#region Title Tests
	/// <summary>
	/// Verifies that a stored title is answered as it is.
	/// </summary>
	[Fact]
	public void ToResponse_WithATitle_ShouldKeepIt()
	{
		var item = new WorkItem(WorkKind.Works, null, null, "Travaux de voirie", "Rue 1", null);

		ParkingDataMapper.ToResponse(item).Title.Should().Be("Travaux de voirie");
	}

	/// <summary>
	/// Verifies that an empty title is replaced by the title of its kind in the language of the request.
	/// </summary>
	/// <param name="language">The language of the request.</param>
	/// <param name="kind">The kind of item.</param>
	/// <param name="expected">The expected title.</param>
	[Theory]
	[InlineData("en", WorkKind.Works, "Roadworks")]
	[InlineData("en", WorkKind.Event, "Event")]
	[InlineData("fr", WorkKind.Works, "Travaux")]
	[InlineData("fr", WorkKind.Event, "Événement")]
	[InlineData("nl", WorkKind.Works, "Wegenwerken")]
	[InlineData("nl", WorkKind.Event, "Evenement")]
	public void ToResponse_WithoutATitle_ShouldAnswerTheTitleOfItsKindInTheLanguageOfTheRequest(string language, WorkKind kind, string expected)
	{
		var item = new WorkItem(kind, null, null, " ", "Rue 1", null);
		var previous = CultureInfo.CurrentUICulture;
		CultureInfo.CurrentUICulture = new CultureInfo(language);
		try
		{
			ParkingDataMapper.ToResponse(item).Title.Should().Be(expected);
		}
		finally
		{
			CultureInfo.CurrentUICulture = previous;
		}
	}
	#endregion
}
