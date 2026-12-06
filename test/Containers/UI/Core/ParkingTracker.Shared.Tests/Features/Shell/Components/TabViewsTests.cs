using Bunit;
using ParkingTracker.Shared.Features.Shell.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.Shared.Tests.Features.Shell.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the layer of the other tabs: nothing is drawn under Here, and each other tab draws its view in a tab
///              panel that the tab labels.
/// </summary>
public sealed class TabViewsTests : UiTestContext
{
	#region Layer Tests
	/// <summary>
	/// Verifies that nothing is drawn under the Here tab.
	/// </summary>
	[Fact]
	public void Render_Here_ShouldDrawNothing()
	{
		var cut = Render<TabViews>();

		cut.Markup.Trim().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that each tab draws its own view in a panel labelled by its tab, and that returning to Here removes the panel.
	/// </summary>
	/// <param name="tab">The tab shown.</param>
	/// <param name="viewId">The id of the view it draws.</param>
	/// <param name="tabId">The id of the tab that labels the panel.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(AppTab.Car, "carView", "tabCar")]
	[InlineData(AppTab.Places, "placesView", "tabPlaces")]
	[InlineData(AppTab.Account, "accountView", "tabAccount")]
	public async Task Select_Tab_ShouldDrawItsViewInALabelledPanel(AppTab tab, string viewId, string tabId)
	{
		var cut = Render<TabViews>();

		await cut.InvokeAsync(() => Resolve<ShellViewModel>().Select(tab));

		var panel = cut.Find("#tabLayer");
		panel.GetAttribute("role").Should().Be("tabpanel");
		panel.GetAttribute("aria-labelledby").Should().Be(tabId);
		panel.QuerySelector("#" + viewId).Should().NotBeNull();

		await cut.InvokeAsync(() => Resolve<ShellViewModel>().Select(AppTab.Here));

		cut.FindAll("#tabLayer").Should().BeEmpty();
	}
	#endregion
}
