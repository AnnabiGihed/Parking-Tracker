using ParkingTracker.ViewModels.Features.Shared.Navigation;
using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.ViewModels.Tests.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="ShellViewModel"/>: the tab selection, the views pushed over the Account tab, and the order of
///              the back button (a pushed view, then a tab other than Here, then the app), with the real back stack.
/// </summary>
public sealed class ShellViewModelTests
{
	#region Selection Tests
	/// <summary>
	/// Verifies that the shell starts on Here, with nothing pushed and nothing on the back stack.
	/// </summary>
	[Fact]
	public void New_ShouldShowHereAndHoldNoBackEntry()
	{
		var back = new BackNavigation();
		using var shell = new ShellViewModel(back);

		shell.Current.Should().Be(AppTab.Here);
		shell.Page.Should().Be(AccountPage.Main);
		shell.Pushed.Should().BeEmpty();
		back.CanGoBack.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that selecting a tab shows it, announces the change once and takes a back entry, and that selecting the same tab again changes nothing.
	/// </summary>
	[Fact]
	public void Select_OtherTab_ShouldShowItAnnounceOnceAndTakeABackEntry()
	{
		var back = new BackNavigation();
		using var shell = new ShellViewModel(back);
		var changes = 0;
		shell.Changed += (_, _) => changes++;

		shell.Select(AppTab.Car);
		shell.Select(AppTab.Car);

		shell.Current.Should().Be(AppTab.Car);
		changes.Should().Be(1);
		back.CanGoBack.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that returning to Here by selection gives the back entry up, so that the phone leaves the app.
	/// </summary>
	[Fact]
	public void Select_Here_ShouldReleaseTheBackEntry()
	{
		var back = new BackNavigation();
		using var shell = new ShellViewModel(back);
		shell.Select(AppTab.Places);

		shell.Select(AppTab.Here);

		shell.Current.Should().Be(AppTab.Here);
		back.CanGoBack.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that leaving the Account tab drops its pushed views and that choosing the tab again goes back to its list.
	/// </summary>
	[Fact]
	public void Select_LeaveOrRepeatAccount_ShouldDropThePushedViews()
	{
		var back = new BackNavigation();
		using var shell = new ShellViewModel(back);
		shell.Push(AccountPage.Card);

		shell.Select(AppTab.Account);
		shell.Page.Should().Be(AccountPage.Main);

		shell.Push(AccountPage.Vehicle);
		shell.Select(AppTab.Car);
		shell.Select(AppTab.Account);

		shell.Pushed.Should().BeEmpty();
	}
	#endregion

	#region Push Tests
	/// <summary>
	/// Verifies that pushing a view shows the Account tab with that view on top, and that the list itself is not pushed.
	/// </summary>
	[Fact]
	public void Push_Card_ShouldShowTheAccountTabWithTheCardOnTop()
	{
		var back = new BackNavigation();
		using var shell = new ShellViewModel(back);

		shell.Push(AccountPage.Main);
		back.CanGoBack.Should().BeFalse();
		shell.Push(AccountPage.Card);

		shell.Current.Should().Be(AppTab.Account);
		shell.Page.Should().Be(AccountPage.Card);
		shell.Pushed.Should().Equal(AccountPage.Card);
	}
	#endregion

	#region Back Tests
	/// <summary>
	/// Verifies the order of the back button: the pushed views one by one, then the tab returns to Here, then nothing is left to close.
	/// </summary>
	[Fact]
	public void Back_PushedViewsThenTab_ShouldPopThenReturnToHereThenLeave()
	{
		var back = new BackNavigation();
		using var shell = new ShellViewModel(back);
		shell.Push(AccountPage.Card);
		shell.Push(AccountPage.Vehicle);

		back.TryGoBack().Should().BeTrue();
		shell.Page.Should().Be(AccountPage.Card);
		back.TryGoBack().Should().BeTrue();
		shell.Current.Should().Be(AppTab.Account);
		shell.Page.Should().Be(AccountPage.Main);
		back.TryGoBack().Should().BeTrue();
		shell.Current.Should().Be(AppTab.Here);

		back.CanGoBack.Should().BeFalse();
		back.TryGoBack().Should().BeFalse();
	}

	/// <summary>
	/// Verifies that something opened over a tab (a sheet, the picker) is closed before the tab: it registered later.
	/// </summary>
	[Fact]
	public void Back_SheetOverTab_ShouldCloseTheSheetFirst()
	{
		var back = new BackNavigation();
		using var shell = new ShellViewModel(back);
		shell.Select(AppTab.Car);
		var sheetClosed = false;
		_ = back.Register(() => sheetClosed = true);

		back.TryGoBack().Should().BeTrue();

		sheetClosed.Should().BeTrue();
		shell.Current.Should().Be(AppTab.Car);
		back.TryGoBack().Should().BeTrue();
		shell.Current.Should().Be(AppTab.Here);
	}

	/// <summary>
	/// Verifies that <see cref="ShellViewModel.GoBack"/> does nothing at Here with nothing pushed.
	/// </summary>
	[Fact]
	public void GoBack_AtHere_ShouldDoNothing()
	{
		using var shell = new ShellViewModel(new BackNavigation());
		var changes = 0;
		shell.Changed += (_, _) => changes++;

		shell.GoBack().Should().BeFalse();

		changes.Should().Be(0);
	}

	/// <summary>
	/// Verifies that disposing the shell gives its back entry up, and that a missing back stack is rejected.
	/// </summary>
	[Fact]
	public void DisposeAndGuard_ShouldReleaseTheEntryAndRejectNull()
	{
		var back = new BackNavigation();
		var shell = new ShellViewModel(back);
		shell.Select(AppTab.Places);

		shell.Dispose();

		back.CanGoBack.Should().BeFalse();
		var create = () => new ShellViewModel(null!); // null on purpose: proves the guard clause rejects it
		create.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
