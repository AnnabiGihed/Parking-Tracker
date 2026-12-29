using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Queries.GetMe;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Backend.Application.Features.CityDocuments.Services;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Services;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using Pivot.Framework.Application.Behaviors;
using Pivot.Framework.Application.Messaging;

namespace ParkingTracker.Backend.Application;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Registers the server use cases for a host: Pivot's mediator with every command and query handler of this assembly,
///              the validation behavior, the validators of this assembly, the composer of the data answers and the expected City documents.
///              The ports that the handlers need are registered by the host and the persistence layer.
/// </summary>
public static class BackendApplicationServiceCollectionExtensions
{
	#region Public Methods
	/// <summary>
	/// Registers the mediator, the handlers, the validation behavior and the validators of this assembly.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddBackendApplication(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		_ = services.AddPivotMediator(options => options
			.RegisterServicesFromAssemblyContaining<GetMeQueryHandler>()
			.AddOpenBehavior(typeof(ValidationPipelineBehavior<,>)));
		_ = services.AddValidatorsFromAssembly(AssemblyReference.Assembly);
		_ = services.AddScoped<PublishedDataComposer>();
		_ = services.AddScoped<CityDocumentAddresses>();
		_ = services.AddScoped(typeof(ResourceStore<>));
		_ = services.AddSingleton<OccupiedSpaceGate>();
		_ = services.AddSingleton<OccupiedSpaceChangeLimit>();
		_ = services.AddScoped<IOccupiedSpaceClaims, OccupiedSpaceClaims>();
		_ = services.AddSingleton<CarShareGate>();
		_ = services.AddScoped<CarAccessResolver>();
		_ = services.AddScoped<CarSessionAccess>();

		// A host with an engine for the answer of a shared car registers it itself (ADR-0058).
		services.TryAddScoped<IPublishedDecisionEngine, UnavailableDecisionEngine>();
		return services;
	}
	#endregion
}
