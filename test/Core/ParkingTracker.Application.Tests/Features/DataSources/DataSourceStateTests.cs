using ParkingTracker.Application.Features.DataSources.Abstractions;
using ParkingTracker.Application.Features.DataSources.Services;

namespace ParkingTracker.Application.Tests.Features.DataSources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of <see cref="DataSourceChoice"/>, <see cref="DataSourceAttempt"/> and <see cref="DataSourceLog"/>: nested attempts
///              restore the outer one, parallel work shares the attempt of its decision and failures and entries are recorded safely.
/// </summary>
public sealed class DataSourceStateTests
{
	#region Choice Tests
	/// <summary>
	/// Verifies that an attempt is current until it is disposed and that a nested one restores the outer one.
	/// </summary>
	[Fact]
	public void Begin_ShouldMakeTheAttemptCurrentUntilDisposed()
	{
		var choice = new DataSourceChoice();

		choice.Current.Should().BeNull();
		using (var outer = choice.Begin(DataSourcePath.Api))
		{
			choice.Current.Should().BeSameAs(outer);
			using (var inner = choice.Begin(DataSourcePath.Upstream))
			{
				choice.Current.Should().BeSameAs(inner);
				inner.Path.Should().Be(DataSourcePath.Upstream);
			}

			choice.Current.Should().BeSameAs(outer);
		}

		choice.Current.Should().BeNull();
	}

	/// <summary>
	/// Verifies that parallel work started inside an attempt sees it, and failures it records land on that attempt.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Current_ForParallelWork_ShouldBeTheAttemptOfTheDecision()
	{
		var choice = new DataSourceChoice();
		using var attempt = choice.Begin(DataSourcePath.Api);

		await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(() => choice.Current!.RecordFailure($"code-{i % 2}"))));

		attempt.Failures.Should().HaveCount(20);
		attempt.HasFailed.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that an attempt with no failure reports none, and that the guards reject bad input.
	/// </summary>
	[Fact]
	public void Attempt_WithoutFailures_ShouldNotHaveFailed()
	{
		var choice = new DataSourceChoice();
		using var attempt = choice.Begin(DataSourcePath.Api);

		attempt.HasFailed.Should().BeFalse();
		attempt.Failures.Should().BeEmpty();
		var blank = () => attempt.RecordFailure(" ");
		var noAction = () => new DataSourceAttempt(DataSourcePath.Api, null!); // null on purpose: proves the guard clause rejects it
		blank.Should().Throw<ArgumentException>();
		noAction.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Log Tests
	/// <summary>
	/// Verifies that entries are kept in order and that only the latest fifty are kept.
	/// </summary>
	[Fact]
	public void Add_ShouldKeepTheLatestEntriesInOrder()
	{
		var log = new DataSourceLog();

		for (var i = 0; i < DataSourceLog.Capacity + 5; i++)
		{
			log.Add($"entry {i}");
		}

		log.Entries.Should().HaveCount(DataSourceLog.Capacity);
		log.Entries[0].Should().Be("entry 5");
		log.Entries[^1].Should().Be($"entry {DataSourceLog.Capacity + 4}");
	}

	/// <summary>
	/// Verifies that a blank entry is rejected.
	/// </summary>
	[Fact]
	public void Add_WithABlankEntry_ShouldThrow()
	{
		var act = () => new DataSourceLog().Add("");

		act.Should().Throw<ArgumentException>();
	}
	#endregion
}
