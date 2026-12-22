using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.VehicleCatalogue.Services;

namespace ParkingTracker.RefreshJobs.Features.VehicleModels;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The curated vehicle makes as they are published now (ADR-0048), which the car model download resolves the makes of the
///              RDW register with: the codes, names and spellings come from the database, never from the code, so a make added to the
///              seed file reaches the next run as soon as the start-up work has published it. A download that finds no published
///              makes stops with an exception: it must never publish models of makes it cannot name.
/// </summary>
public sealed class PublishedVehicleMakes
{
	#region Fields
	/// <summary>
	/// Opens the scope that holds the reader of the published data.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishedVehicleMakes"/> class.
	/// </summary>
	/// <param name="scopeFactory">Opens the scope that holds the reader of the published data.</param>
	/// <exception cref="ArgumentNullException"><paramref name="scopeFactory"/> is <see langword="null"/>.</exception>
	public PublishedVehicleMakes(IServiceScopeFactory scopeFactory)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		this.scopeFactory = scopeFactory;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the published vehicle makes and builds the resolver of their spellings.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The resolver.</returns>
	/// <exception cref="InvalidOperationException">No vehicle makes are published, or their spellings collide.</exception>
	public async Task<VehicleMakeResolver> ReadAsync(CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var reader = scope.ServiceProvider.GetRequiredService<IPublishedDataReader>();
			var makes = await reader.ReadVehicleMakesAsync(new DataQuery(AreaCode.Region), cancellationToken).ConfigureAwait(false);
			if (makes.Sources.Count == 0 || makes.Rows.Count == 0)
			{
				throw new InvalidOperationException("The vehicle makes are not published, so the models have no make to belong to."); // not-user-text: diagnostic of the jobs host, logged and never shown
			}

			var resolver = VehicleMakeResolver.Create(makes.Rows);
			return resolver.IsSuccess ? resolver.Value : throw new InvalidOperationException($"The published vehicle makes cannot be resolved: {resolver.Error.Code}"); // not-user-text: diagnostic of the jobs host, logged and never shown
		}
	}
	#endregion
}
