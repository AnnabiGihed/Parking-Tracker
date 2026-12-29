using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.Cards.Services.Expiry;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.CarParks.Abstractions;
using ParkingTracker.Application.Features.CarParks.Services;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Sectors.Services;
using ParkingTracker.Application.Features.SpotDecisions.Services;
using Pivot.Framework.Application.Behaviors;
using Pivot.Framework.Application.Messaging;
using Pivot.Framework.Tools.DependencyInjection.Abstractions;
using Pivot.Framework.Tools.DependencyInjection;

namespace ParkingTracker.Application;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Registers the Application layer: the parking watcher, alert coordinator, timer restorer, reminder alarm guard, paid-hours alert
///              planner and home screen widget updater, the Pivot mediator with
///              every query and command handler of this assembly, the FluentValidation validators of this assembly, the
///              validation pipeline behavior, called from the composition root.
/// </summary>
public sealed class ApplicationServiceInstaller : BaseServiceInstaller, IServiceInstaller
{
	#region IServiceInstaller Implementation
	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public void Install(IServiceCollection services, IConfiguration configuration, bool includeConventionBasedRegistration = true)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);

		services.AddPivotMediator(options => options
			.RegisterServicesFromAssemblyContaining<ApplicationServiceInstaller>()
			.AddOpenBehavior(typeof(ValidationPipelineBehavior<,>)));

		services.AddValidatorsFromAssembly(AssemblyReference.Assembly);

		// One instance: the outcome of the official-document check is kept in memory between decisions.
		services.AddSingleton<IOfficialListChecker, OfficialListChecker>();
		services.AddTransient<IDecisionContextFactory, DecisionContextFactory>();
		services.AddTransient<IDecisionStepRunner, DecisionStepRunner>();
		services.AddTransient<IAreaStatusProvider, AreaStatusProvider>();

		// One instance each: the watcher holds the detector of the background service, the coordinator and the restorer are
		// stateless; the host reaches all three from the root provider, outside the scope of the web view.
		services.AddSingleton<DetectionDiagnostics>();
		services.AddSingleton<ParkingWatcher>();
		services.AddTransient<ICarDecider, CarDecider>();
		services.AddSingleton<IParkingAlertCoordinator, ParkingAlertCoordinator>();
		services.AddSingleton<ActivityPermissionPrompter>();
		services.AddSingleton<TimerRestorer>();
		services.AddSingleton<ReminderAlarmGuard>();

		// One instance: it holds the plan in memory and orders the calls that change its alarms.
		services.AddSingleton<IMoveCarAlertPlanner, MoveCarAlertPlanner>();

		// One instance: it orders the calls that change the alarms of the card expiry reminders.
		services.AddSingleton<ICardExpiryReminderPlanner, CardExpiryReminderPlanner>();

		// One instance: it orders the drawings of the home screen widget, which the host provides (ADR-0057).
		services.AddSingleton<ICarWidgetReader, CarWidgetReader>();
		services.AddSingleton<ICarWidgetUpdater, CarWidgetUpdater>();

		// One instance: the handler of a parking reads the list that the background service keeps up to date.
		services.AddSingleton<ICarParkDirectory, CarParkDirectory>();

		// One instance: the sender holds the events that wait for their random delay, and a withdrawal or a sign-out drops them all.
		services.AddSingleton<IAvailabilitySender, AvailabilitySender>();
		services.AddSingleton<IAvailabilityEligibility, AvailabilityEligibility>();
		services.AddSingleton<ISegmentLookup, SegmentLookup>();
		services.AddSingleton<IRandomSource, SystemRandomSource>();

		if (includeConventionBasedRegistration)
		{
			IncludeConventionBasedRegistrations(services, configuration, [AssemblyReference.Assembly]);
		}
	}
	#endregion
}
