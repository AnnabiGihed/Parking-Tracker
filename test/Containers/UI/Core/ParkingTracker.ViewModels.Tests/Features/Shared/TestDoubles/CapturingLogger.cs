using Microsoft.Extensions.Logging;

namespace ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A logger that keeps what was logged, so that a test can check the level, the text and the exception of a log entry,
///              for example that a failure is logged without personal data.
/// </summary>
/// <typeparam name="T">The category of the logger.</typeparam>
internal sealed class CapturingLogger<T> : ILogger<T>
{
	#region Properties
	/// <summary>
	/// Gets what was logged, in order.
	/// </summary>
	public List<LogEntry> Entries { get; } = [];
	#endregion

	#region ILogger Implementation
	/// <inheritdoc />
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
	{
		return null;
	}

	/// <inheritdoc />
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc />
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		ArgumentNullException.ThrowIfNull(formatter);
		Entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One entry of the log.
	/// </summary>
	/// <param name="Level">The level of the entry.</param>
	/// <param name="Text">The formatted message.</param>
	/// <param name="Exception">The exception that was logged, or <see langword="null"/>.</param>
	public sealed record LogEntry(LogLevel Level, string Text, Exception? Exception);
	#endregion
}
