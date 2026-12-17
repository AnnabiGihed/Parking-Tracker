using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParkingTracker.ApiService.Features.ClientConfig;

namespace ParkingTracker.Api.E2E.Tests.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests that a deployment that still sets a removed data source mode (<c>Upstream</c> or <c>ApiWithUpstreamFallback</c>,
///              ADR-0043 follow-up A) starts: the options validate, a warning names each such setting, and a setting that holds
///              <c>Api</c> or nothing logs no warning. The tests need no database.
/// </summary>
public sealed class ClientConfigRemovedModeTests
{
	#region Tests
	/// <summary>
	/// Verifies that a removed mode is accepted at start-up and logged as ignored, naming its setting.
	/// </summary>
	/// <param name="mode">The removed mode.</param>
	[Theory]
	[InlineData("Upstream")]
	[InlineData("ApiWithUpstreamFallback")]
	public void Start_RemovedModeInTheSettings_ShouldValidateAndWarn(string mode)
	{
		var logs = new CapturingLoggerProvider();
		using var provider = Build(logs, new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["ClientConfig:DataSourceMode"] = mode,
			["ClientConfig:OwnerDataSourceMode"] = mode,
		});

		var options = provider.GetRequiredService<IOptions<ClientConfigOptions>>().Value;

		options.MinimumAppVersion.Should().Be("0.0.0");
		logs.Warnings.Should().HaveCount(2);
		logs.Warnings.Should().Contain(message => message.Contains("DataSourceMode", StringComparison.Ordinal) && message.Contains(mode, StringComparison.Ordinal));
		logs.Warnings.Should().Contain(message => message.Contains("OwnerDataSourceMode", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the mode <c>Api</c> and no setting at all log no warning.
	/// </summary>
	/// <param name="mode">The mode, or <see langword="null"/> for none.</param>
	[Theory]
	[InlineData("Api")]
	[InlineData(null)]
	public void Start_ApiOrNoMode_ShouldNotWarn(string? mode)
	{
		var logs = new CapturingLoggerProvider();
		using var provider = Build(logs, new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["ClientConfig:DataSourceMode"] = mode,
			["ClientConfig:OwnerDataSourceMode"] = mode,
		});

		_ = provider.GetRequiredService<IOptions<ClientConfigOptions>>().Value;

		logs.Warnings.Should().BeEmpty();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a provider with the client configuration registered the way the host registers it.
	/// </summary>
	/// <param name="logs">Captures the log.</param>
	/// <param name="settings">The settings of the ClientConfig section.</param>
	/// <returns>The provider.</returns>
	private static ServiceProvider Build(CapturingLoggerProvider logs, Dictionary<string, string?> settings)
	{
		var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
		var services = new ServiceCollection();
		_ = services.AddLogging(builder => builder.AddProvider(logs));
		_ = services.AddParkingClientConfig(configuration);
		return services.BuildServiceProvider();
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A log provider that keeps the text of every warning, so a test can read what the host logged.
	/// </summary>
	private sealed class CapturingLoggerProvider : ILoggerProvider
	{
		#region Properties
		/// <summary>
		/// Gets the messages of the warnings logged so far.
		/// </summary>
		public List<string> Warnings { get; } = [];
		#endregion

		#region ILoggerProvider Implementation
		/// <inheritdoc />
		public ILogger CreateLogger(string categoryName) => new CapturingLogger(this);

		/// <inheritdoc />
		public void Dispose()
		{
		}
		#endregion

		#region Nested Types
		/// <summary>
		/// Author      : Gihed Annabi
		/// Date        : 12-2026
		/// Purpose     : The logger of <see cref="CapturingLoggerProvider"/>; it records warnings and ignores the rest.
		/// </summary>
		/// <param name="owner">The provider that keeps the messages.</param>
		private sealed class CapturingLogger(CapturingLoggerProvider owner) : ILogger
		{
			#region ILogger Implementation
			/// <inheritdoc />
			public IDisposable? BeginScope<TState>(TState state)
				where TState : notnull => null;

			/// <inheritdoc />
			public bool IsEnabled(LogLevel logLevel) => true;

			/// <inheritdoc />
			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			{
				if (logLevel == LogLevel.Warning)
				{
					owner.Warnings.Add(formatter(state, exception));
				}
			}
			#endregion
		}
		#endregion
	}
	#endregion
}
