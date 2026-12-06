using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.AdminApi;
using Radzen;

namespace ParkingTracker.AdminWeb.Tests.Features.Pages;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The bUnit context every page test starts from: the Radzen services, JavaScript interop in loose mode (Radzen calls it
///              for layout only), a clock the test controls and a substitute for the admin API client that each test programs.
/// </summary>
public sealed class PageTestContext : BunitContext
{
	#region Properties
	/// <summary>
	/// Gets the substitute for the admin API client.
	/// </summary>
	public IAdminApiClient Api { get; } = Substitute.For<IAdminApiClient>();

	/// <summary>
	/// Gets the clock the pages read.
	/// </summary>
	public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero));
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PageTestContext"/> class.
	/// </summary>
	public PageTestContext()
	{
		JSInterop.Mode = JSRuntimeMode.Loose;
		_ = Services.AddRadzenComponents();
		_ = Services.AddSingleton(Api);
		_ = Services.AddSingleton<TimeProvider>(Clock);
	}
	#endregion
}
