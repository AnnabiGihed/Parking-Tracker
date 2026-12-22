using Microsoft.Extensions.Options;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.RefreshJobs.Features.Upstream;

namespace ParkingTracker.RefreshJobs.Features.VehicleModels;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Makes the download of the car models of one run (ADR-0048): it reads the published makes, which decide what the run
///              keeps, and hands them, the page reader and the RDW settings of the host to a new <see cref="VehicleModelsDownload"/>. A
///              download is new for every run and must not be reused.
/// </summary>
public sealed class VehicleModelsDownloads
{
	#region Fields
	/// <summary>
	/// Reads the answer of the register.
	/// </summary>
	private readonly UpstreamPageReader reader;

	/// <summary>
	/// Reads the published vehicle makes.
	/// </summary>
	private readonly PublishedVehicleMakes makes;

	/// <summary>
	/// The settings of the RDW read.
	/// </summary>
	private readonly RefreshJobsOptions.RdwSettings settings;

	/// <summary>
	/// The log of a download.
	/// </summary>
	private readonly ILogger<VehicleModelsDownloads> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleModelsDownloads"/> class.
	/// </summary>
	/// <param name="reader">Reads the answer of the register.</param>
	/// <param name="makes">Reads the published vehicle makes.</param>
	/// <param name="options">The settings of the host.</param>
	/// <param name="logger">The log of a download.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public VehicleModelsDownloads(UpstreamPageReader reader, PublishedVehicleMakes makes, IOptions<RefreshJobsOptions> options, ILogger<VehicleModelsDownloads> logger)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(makes);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(logger);
		this.reader = reader;
		this.makes = makes;
		settings = options.Value.Rdw;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Creates the download of one run.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read of the published makes.</param>
	/// <returns>The new download.</returns>
	/// <exception cref="InvalidOperationException">No vehicle makes are published.</exception>
	public async Task<VehicleModelsDownload> CreateAsync(CancellationToken cancellationToken)
	{
		var resolver = await makes.ReadAsync(cancellationToken).ConfigureAwait(false);
		return new VehicleModelsDownload(reader, resolver, settings.AppToken, settings.Timeout, logger);
	}
	#endregion
}
