using Microsoft.Extensions.Logging;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A logger that keeps the formatted text of every message it receives, so that a test can prove what a component writes
///              to the log, for example that no position is in it. It logs at every level.
/// </summary>
/// <typeparam name="T">The category of the logger.</typeparam>
public sealed class RecordingLogger<T> : ILogger<T>
{
	#region Fields
	/// <summary>
	/// The formatted messages, in the order they were logged.
	/// </summary>
	private readonly List<string> messages = [];
	#endregion

	#region Properties
	/// <summary>
	/// Gets the formatted messages, in the order they were logged.
	/// </summary>
	public IReadOnlyList<string> Messages => messages;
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
		messages.Add(formatter(state, exception));
	}
	#endregion
}
