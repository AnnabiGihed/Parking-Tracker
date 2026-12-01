#if DEBUG
using Android.Util;
using Microsoft.Extensions.Logging;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Writes the log of a Debug build to logcat under the tag <c>ParkingTracker</c>. The logger of
///              <c>Microsoft.Extensions.Logging.Debug</c> writes only while a debugger is attached, so a build that is installed and
///              run on its own showed no line at all. A Release build has no such provider.
/// </summary>
internal sealed class LogcatLoggerProvider : ILoggerProvider
{
	#region Constants
	/// <summary>
	/// The tag of every line in logcat.
	/// </summary>
	public const string Tag = "ParkingTracker";
	#endregion

	#region ILoggerProvider Implementation
	/// <inheritdoc />
	public ILogger CreateLogger(string categoryName) => new LogcatLogger(categoryName);

	/// <inheritdoc />
	public void Dispose()
	{
		// Nothing is held: every line goes straight to logcat.
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 11-2026
	/// Purpose     : The logger of one category: one logcat line per message, with the exception on the next lines.
	/// </summary>
	private sealed class LogcatLogger : ILogger
	{
		#region Fields
		/// <summary>
		/// The short name of the category, the class that logs.
		/// </summary>
		private readonly string category;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="LogcatLogger"/> class.
		/// </summary>
		/// <param name="categoryName">The full name of the category.</param>
		public LogcatLogger(string categoryName)
		{
			var dot = categoryName.LastIndexOf('.');
			category = dot < 0 ? categoryName : categoryName[(dot + 1)..];
		}
		#endregion

		#region ILogger Implementation
		/// <inheritdoc />
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
		{
			return null;
		}

		/// <inheritdoc />
		public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

		/// <inheritdoc />
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);
			if (!IsEnabled(logLevel))
			{
				return;
			}

			var message = $"{category}: {formatter(state, exception)}";
			if (exception is not null)
			{
				message += Environment.NewLine + exception;
			}

			Android.Util.Log.WriteLine(ToPriority(logLevel), Tag, message);
		}
		#endregion

		#region Private Helpers
		/// <summary>
		/// Maps the level of the logger to the priority of logcat.
		/// </summary>
		/// <param name="level">The level.</param>
		/// <returns>The priority.</returns>
		private static LogPriority ToPriority(LogLevel level)
		{
			return level switch
			{
				LogLevel.Trace => LogPriority.Verbose,
				LogLevel.Debug => LogPriority.Debug,
				LogLevel.Information => LogPriority.Info,
				LogLevel.Warning => LogPriority.Warn,
				LogLevel.Error => LogPriority.Error,
				_ => LogPriority.Assert,
			};
		}
		#endregion
	}
	#endregion
}
#endif
