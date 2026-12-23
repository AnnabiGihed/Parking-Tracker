using Microsoft.Extensions.Options;
using ParkingTracker.ApiService.Features.CityDocuments;

namespace ParkingTracker.ApiService.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the settings of the client configuration endpoint and checks them when the host starts, so a
///              minimum version above the latest one keeps the API from starting instead of locking phones out. A removed data source
///              mode that an older deployment still sets is logged as ignored and never refused.
/// </summary>
public static partial class ClientConfigExtensions
{
	#region Public Methods
	/// <summary>
	/// Registers the client configuration settings and the City documents the answer asks for.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration with the ClientConfig section.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingClientConfig(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);
		_ = services.AddOptions<ClientConfigOptions>()
			.Bind(configuration.GetSection(ClientConfigOptions.SectionName))
			.PostConfigure<ILoggerFactory>(WarnAboutRemovedModes)
			.ValidateOnStart();
		_ = services.AddSingleton<IValidateOptions<ClientConfigOptions>, ClientConfigOptionsValidator>();
		_ = services.AddScoped<CityDocumentsWanted>();
		return services;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Logs a warning for each data source mode setting that holds something other than <c>Api</c>, because the server ignores it.
	/// </summary>
	/// <param name="options">The bound settings.</param>
	/// <param name="loggerFactory">Creates the logger.</param>
	private static void WarnAboutRemovedModes(ClientConfigOptions options, ILoggerFactory loggerFactory)
	{
		var logger = loggerFactory.CreateLogger(typeof(ClientConfigExtensions));
		WarnIfRemoved(logger, nameof(ClientConfigOptions.DataSourceMode), options.DataSourceMode);
		WarnIfRemoved(logger, nameof(ClientConfigOptions.OwnerDataSourceMode), options.OwnerDataSourceMode);
	}

	/// <summary>
	/// Logs one setting when it is set to a value other than <c>Api</c>.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="key">The name of the setting.</param>
	/// <param name="value">The configured value.</param>
	private static void WarnIfRemoved(ILogger logger, string key, string? value)
	{
		if (!string.IsNullOrEmpty(value) && !string.Equals(value, ClientConfigOptions.Api, StringComparison.Ordinal))
		{
			LogRemovedMode(logger, key, value);
		}
	}

	/// <summary>
	/// Logs that a removed mode is ignored.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="key">The name of the setting.</param>
	/// <param name="value">The configured value.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "ClientConfig:{Key} is {Value}, a data source mode that was removed (ADR-0043); the server answers Api and ignores it. Delete the setting.")]
	private static partial void LogRemovedMode(ILogger logger, string key, string value);
	#endregion
}
