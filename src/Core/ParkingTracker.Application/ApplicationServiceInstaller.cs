using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Application.Features.DataSources.Abstractions;
using ParkingTracker.Application.Features.DataSources.Behaviors;
using ParkingTracker.Application.Features.DataSources.Services;
using ParkingTracker.Application.Features.ParkingDetection.Services;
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
/// Purpose     : Registers the Application layer: the parking watcher, alert coordinator and timer restorer, the Pivot mediator with
///              every query and command handler of this assembly, the FluentValidation validators of this assembly, the
///              validation pipeline behavior and the data source fallback behavior, called from the composition root.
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
			.AddOpenBehavior(typeof(ValidationPipelineBehavior<,>))
			.AddOpenBehavior(typeof(DataSourceFallbackBehavior<,>)));

		// One instance each, registered before the convention scan: the choice follows the asynchronous flow of a decision, not a
		// scope (the map asks several decisions at once and the shared official-list check outlives every scope), and the log is the
		// app's one memory of which path answered.
		services.AddSingleton<IDataSourceChoice, DataSourceChoice>();
		services.AddSingleton<IDataSourceLog, DataSourceLog>();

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
		services.AddSingleton<IParkingAlertCoordinator, ParkingAlertCoordinator>();
		services.AddSingleton<ActivityPermissionPrompter>();
		services.AddSingleton<TimerRestorer>();

		if (includeConventionBasedRegistration)
		{
			IncludeConventionBasedRegistrations(services, configuration, [AssemblyReference.Assembly]);
		}
	}
	#endregion
}
