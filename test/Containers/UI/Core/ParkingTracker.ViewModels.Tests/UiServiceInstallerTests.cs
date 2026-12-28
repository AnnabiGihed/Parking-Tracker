using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.Application.Features.Cards.Services.Expiry;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Features.AccountResources;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="UiServiceInstaller"/> and <see cref="AssemblyReference"/>: the view models resolve once the
///              ports are registered, one instance per scope, and missing arguments are rejected.
/// </summary>
public sealed class UiServiceInstallerTests
{
	#region Install Tests
	/// <summary>
	/// Verifies that the screen's view models resolve and are shared inside a scope.
	/// </summary>
	[Fact]
	public void Install_ServicesRegistered_ShouldResolveViewModelsOncePerScope()
	{
		var services = new ServiceCollection();
		services.AddSingleton(Substitute.For<ISender>());
		services.AddSingleton(Substitute.For<ILocationTracker>());
		services.AddSingleton(Substitute.For<ILocationPermissions>());
		services.AddSingleton(Substitute.For<ISettingsStore>());
		services.AddSingleton(Substitute.For<ILinkLauncher>());
		services.AddSingleton(Substitute.For<IAlarmScheduler>());
		services.AddSingleton<TimerRestorer>();
		services.AddSingleton(Substitute.For<IMoveCarAlertPlanner>());
		services.AddSingleton(Substitute.For<ICardExpiryReminderPlanner>());
		services.AddSingleton(Substitute.For<ICarWidgetUpdater>());
		services.AddSingleton(Substitute.For<INotifier>());
		services.AddSingleton(Substitute.For<IParkingAlertCoordinator>());
		services.AddSingleton(Substitute.For<IActivityRecognitionPermissions>());
		var referenceData = Substitute.For<IReferenceData>();
		referenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new ReferenceDataSet([], [], [], [])));
		services.AddSingleton(referenceData);
		services.AddSingleton(Substitute.For<INetworkStatus>());
		new UiServiceInstaller().Install(services, new ConfigurationBuilder().Build());
		using var provider = services.BuildServiceProvider(validateScopes: true);
		using var scope = provider.CreateScope();

		var first = scope.ServiceProvider.GetRequiredService<SpotCheckViewModel>();

		first.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<SpotCheckViewModel>());
		first.Nearest.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<NearestSpotViewModel>());
	}

	/// <summary>
	/// Verifies that the account reset, the shell and the language rule share one instance of each per scope.
	/// </summary>
	[Fact]
	public void Install_AccountServicesRegistered_ShouldShareOneInstanceOfEachPerScope()
	{
		var services = new ServiceCollection();
		services.AddSingleton(Substitute.For<ISender>());
		services.AddSingleton(Substitute.For<ILocationTracker>());
		services.AddSingleton(Substitute.For<ILocationPermissions>());
		services.AddSingleton(Substitute.For<ISettingsStore>());
		services.AddSingleton(Substitute.For<ILinkLauncher>());
		services.AddSingleton(Substitute.For<IAlarmScheduler>());
		services.AddSingleton<TimerRestorer>();
		services.AddSingleton(Substitute.For<IMoveCarAlertPlanner>());
		services.AddSingleton(Substitute.For<ICardExpiryReminderPlanner>());
		services.AddSingleton(Substitute.For<ICarWidgetUpdater>());
		services.AddSingleton(Substitute.For<INotifier>());
		services.AddSingleton(Substitute.For<IParkingAlertCoordinator>());
		services.AddSingleton(Substitute.For<IActivityRecognitionPermissions>());
		services.AddSingleton(Substitute.For<IReferenceData>());
		services.AddSingleton(Substitute.For<INetworkStatus>());
		services.AddSingleton(Substitute.For<IPlacesStore>());
		services.AddSingleton(Substitute.For<IVehicleStore>());
		services.AddSingleton(Substitute.For<IVehicleModels>());
		services.AddSingleton(Substitute.For<ISessionClient>());
		services.AddSingleton(Substitute.For<IGoogleSignIn>());
		AddSharingPorts(services);
		services.AddSingleton(Substitute.For<IPreferencesClient>());
		services.AddSingleton(Substitute.For<IPendingWriteFlusher>());
		services.AddSingleton(Substitute.For<ILanguageStore>());
		services.AddSingleton(Substitute.For<ILanguageApplier>());
		services.AddSingleton(Substitute.For<IPhoneLocales>());
		services.AddSingleton(Substitute.For<IAvailabilitySender>());
		services.AddSingleton(Substitute.For<IAvailabilityConsent>());
		services.AddSingleton(Substitute.For<IOccupiedSpaceConsent>());
		services.AddSingleton(Substitute.For<IAppVisibility>());
		services.AddSingleton<AccountDataResetNotice>();
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		new UiServiceInstaller().Install(services, new ConfigurationBuilder().Build());
		using var provider = services.BuildServiceProvider(validateScopes: true);
		using var scope = provider.CreateScope();

		var reset = scope.ServiceProvider.GetRequiredService<AccountDataReset>();

		reset.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<AccountDataReset>());
		scope.ServiceProvider.GetRequiredService<ShellViewModel>().Should().BeSameAs(scope.ServiceProvider.GetRequiredService<ShellViewModel>());
		scope.ServiceProvider.GetRequiredService<ILanguageSync>().Should().BeSameAs(scope.ServiceProvider.GetRequiredService<LanguageViewModel>());
	}

	/// <summary>
	/// Verifies that missing arguments are rejected.
	/// </summary>
	[Fact]
	public void Install_NullArguments_ShouldThrowArgumentNullException()
	{
		var installer = new UiServiceInstaller();

		var noServices = () => installer.Install(null!, new ConfigurationBuilder().Build()); // null on purpose: proves the guard clause rejects it
		var noConfiguration = () => installer.Install(new ServiceCollection(), null!); // null on purpose: proves the guard clause rejects it

		noServices.Should().Throw<ArgumentNullException>();
		noConfiguration.Should().Throw<ArgumentNullException>();
	}

	/// <summary>
	/// Verifies that the reference points at the ViewModels assembly.
	/// </summary>
	[Fact]
	public void Assembly_Reference_ShouldBeTheViewModelsAssembly()
	{
		AssemblyReference.Assembly.GetName().Name.Should().Be("ParkingTracker.ViewModels");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Registers the ports of the session and of the shared car.
	/// </summary>
	/// <param name="services">The services.</param>
	private static void AddSharingPorts(IServiceCollection services)
	{
		services.AddSingleton(Substitute.For<ISessionTokenStore>());
		services.AddSingleton(Substitute.For<ICarShareClient>());
		services.AddSingleton(Substitute.For<ICarDecider>());
		services.AddSingleton(Substitute.For<IClientConfigProvider>());
	}
	#endregion
}
