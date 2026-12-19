using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.ApiService.Features.Availability;
using ParkingTracker.Backend.Application.Features.Availability.Commands.Publish;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Api.E2E.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="AvailabilityPublisherService"/> (ADR-0045 section 3) with a clock the test moves: it publishes once when it
///              starts, again at each 10-minute boundary and not between them, and a failed run does not end the loop, so the next boundary is the retry.
/// </summary>
public sealed class AvailabilityPublisherServiceTests
{
	#region Tests
	/// <summary>
	/// Verifies that the service publishes at start-up and then once per boundary, and does not publish in between.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_ShouldPublishAtStartAndAtEachBoundary()
	{
		using var waits = new SemaphoreSlim(0);
		var clock = new ObservedClock(new DateTimeOffset(2026, 12, 18, 14, 37, 0, TimeSpan.Zero), waits);
		using var published = new SemaphoreSlim(0);
		var sender = Substitute.For<ISender>();
		_ = sender.Send(Arg.Any<PublishAvailabilityCommand>(), Arg.Any<CancellationToken>()).Returns(callInfo =>
		{
			_ = published.Release();
			return Task.FromResult(Result.Success(0));
		});
		using var service = Create(sender, clock, new RecordingLogger());

		await service.StartAsync(CancellationToken.None);
		await WaitForPublicationAsync(published);
		await WaitForPublicationAsync(waits);
		clock.Advance(TimeSpan.FromMinutes(2));
		clock.Advance(TimeSpan.FromMinutes(1));
		await WaitForPublicationAsync(published);
		await sender.Received(2).Send(Arg.Any<PublishAvailabilityCommand>(), Arg.Any<CancellationToken>());
		await WaitForPublicationAsync(waits);
		clock.Advance(TimeSpan.FromMinutes(10));
		await WaitForPublicationAsync(published);
		await sender.Received(3).Send(Arg.Any<PublishAvailabilityCommand>(), Arg.Any<CancellationToken>());

		await service.StopAsync(CancellationToken.None);
	}

	/// <summary>
	/// Verifies that a run that throws is logged and does not end the loop: the next boundary publishes again and succeeds.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenAPublicationFails_ShouldLogItAndSucceedAtTheNextBoundary()
	{
		using var waits = new SemaphoreSlim(0);
		var clock = new ObservedClock(new DateTimeOffset(2026, 12, 18, 14, 37, 0, TimeSpan.Zero), waits);
		using var published = new SemaphoreSlim(0);
		var logger = new RecordingLogger();
		var sender = Substitute.For<ISender>();
		_ = sender.Send(Arg.Any<PublishAvailabilityCommand>(), Arg.Any<CancellationToken>()).Returns(
			callInfo =>
			{
				_ = published.Release();
				return Task.FromException<Result<int>>(new InvalidOperationException("database down"));
			},
			callInfo =>
			{
				_ = published.Release();
				return Task.FromResult(Result.Success(1));
			});
		using var service = Create(sender, clock, logger);

		await service.StartAsync(CancellationToken.None);
		await WaitForPublicationAsync(published);
		await WaitForPublicationAsync(waits);
		clock.Advance(TimeSpan.FromMinutes(3));
		await WaitForPublicationAsync(published);
		await service.StopAsync(CancellationToken.None);

		logger.Warnings.Should().ContainSingle().Which.Should().BeOfType<InvalidOperationException>();
		await sender.Received(2).Send(Arg.Any<PublishAvailabilityCommand>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the service over a sender that is resolved from a scope, as in the host.
	/// </summary>
	/// <param name="sender">The sender.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="logger">The log that records what the service logs.</param>
	/// <returns>The service.</returns>
	private static AvailabilityPublisherService Create(ISender sender, TimeProvider clock, ILogger<AvailabilityPublisherService> logger)
	{
		var services = new ServiceCollection();
		_ = services.AddSingleton(sender);
		var provider = services.BuildServiceProvider();
		return new AvailabilityPublisherService(provider.GetRequiredService<IServiceScopeFactory>(), clock, logger);
	}

	/// <summary>
	/// Waits until the sender signals one more publication, for at most five seconds; the signal replaces any fixed pause.
	/// </summary>
	/// <param name="published">The signal the sender raises on each publication, or the clock raises each time the service starts waiting for a boundary.</param>
	/// <returns>A task that completes when the signal came.</returns>
	private static async Task WaitForPublicationAsync(SemaphoreSlim published)
	{
		(await published.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false)).Should().BeTrue("the service should have reached the next step");
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A clock the test moves that tells when the service starts waiting for its next boundary, so the test advances time only
	///              after the wait exists and needs no real pause.
	/// </summary>
	/// <param name="start">The first moment of the clock.</param>
	/// <param name="waits">Raised each time a timer is created on the clock.</param>
	private sealed class ObservedClock(DateTimeOffset start, SemaphoreSlim waits) : FakeTimeProvider(start)
	{
		#region Overrides
		/// <inheritdoc />
		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			var timer = base.CreateTimer(callback, state, dueTime, period);
			_ = waits.Release();
			return timer;
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A log that keeps the exceptions of the warnings written to it, so a test can tell that a failure was logged.
	/// </summary>
	private sealed class RecordingLogger : ILogger<AvailabilityPublisherService>
	{
		#region Properties
		/// <summary>
		/// Gets the exceptions of the warnings, in the order they were written.
		/// </summary>
		public List<Exception?> Warnings { get; } = [];
		#endregion

		#region ILogger Implementation
		/// <inheritdoc />
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
		{
			return null;
		}

		/// <inheritdoc />
		public bool IsEnabled(LogLevel logLevel)
		{
			return true;
		}

		/// <inheritdoc />
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel == LogLevel.Warning)
			{
				Warnings.Add(exception);
			}
		}
		#endregion
	}
	#endregion
}
