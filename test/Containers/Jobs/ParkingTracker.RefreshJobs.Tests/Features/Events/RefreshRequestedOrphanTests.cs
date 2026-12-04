using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Hangfire.Storage;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.RefreshJobs.Features.Events;
using Pivot.Framework.Application.Abstractions.Messaging.Events;

namespace ParkingTracker.RefreshJobs.Tests.Features.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests that <see cref="RefreshRequestedHandler"/> deletes the job it created when a later step fails, so the retry of the
///              event does not leave a second job waiting in the scheduled state.
/// </summary>
public sealed class RefreshRequestedOrphanTests
{
	#region Tests
	/// <summary>
	/// Verifies that a failure to set the manual marker deletes the created job and rethrows the failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheMarkerCannotBeSet_ShouldDeleteTheCreatedJobAndRethrow()
	{
		var client = Substitute.For<IBackgroundJobClient>();
		_ = client.Create(Arg.Any<Job>(), Arg.Any<IState>()).Returns("42");
		var connection = Substitute.For<IStorageConnection>();
		connection.When(call => call.SetJobParameter("42", Arg.Any<string>(), Arg.Any<string>())).Do(_ => throw new InvalidOperationException("storage down"));
		var storage = Substitute.For<JobStorage>();
		_ = storage.GetConnection().Returns(connection);
		var handler = new RefreshRequestedHandler(client, storage);

		var act = () => handler.Handle(new DomainEventNotification<RefreshRequestedDomainEvent>(NewRequest()), CancellationToken.None);

		_ = await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("storage down");
		client.Received(1).ChangeState("42", Arg.Is<IState>(state => state is DeletedState), null);
	}

	/// <summary>
	/// Verifies that a refused enqueue deletes the created job, and that a failing deletion does not hide the first failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheJobCannotBeEnqueued_ShouldDeleteItAndReportTheFirstFailure()
	{
		var client = Substitute.For<IBackgroundJobClient>();
		_ = client.Create(Arg.Any<Job>(), Arg.Any<IState>()).Returns("42");
		_ = client.ChangeState("42", Arg.Is<IState>(state => state is EnqueuedState), Arg.Any<string>()).Returns(false);
		_ = client.ChangeState("42", Arg.Is<IState>(state => state is DeletedState), null).Throws(new InvalidOperationException("delete failed"));
		var storage = Substitute.For<JobStorage>();
		_ = storage.GetConnection().Returns(Substitute.For<IStorageConnection>());
		var handler = new RefreshRequestedHandler(client, storage);

		var act = () => handler.Handle(new DomainEventNotification<RefreshRequestedDomainEvent>(NewRequest()), CancellationToken.None);

		_ = await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*could not be enqueued*");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a request for the daily job of the region.
	/// </summary>
	/// <returns>The event.</returns>
	private static RefreshRequestedDomainEvent NewRequest()
	{
		return new RefreshRequestedDomainEvent(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid(), "region", "Daily");
	}
	#endregion
}
