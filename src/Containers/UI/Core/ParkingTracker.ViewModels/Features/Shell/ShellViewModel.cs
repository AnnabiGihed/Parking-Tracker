using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Navigation;

namespace ParkingTracker.ViewModels.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The state of the tab shell (ADR-0040): which of the four tabs is shown and which views are pushed over the Account tab.
///              It joins the back button of the phone: while a tab other than Here is shown, or a view is pushed, it holds one entry
///              of <see cref="IBackNavigation"/>, whose action pops the newest pushed view, then returns to Here. Screens opened
///              later (sheets, the map picker) register after it, so the back button closes them first. At Here with nothing
///              pushed it holds no entry, so the phone leaves the app.
/// </summary>
public sealed class ShellViewModel : ViewModelBase, IDisposable
{
	#region Fields
	/// <summary>
	/// The stack of things the back button closes.
	/// </summary>
	private readonly IBackNavigation backNavigation;

	/// <summary>
	/// The views pushed over the Account tab, the newest last.
	/// </summary>
	private readonly List<AccountPage> pushed = [];

	/// <summary>
	/// The entry this view model holds on the back stack, or <see langword="null"/> when it holds none.
	/// </summary>
	private IDisposable? backRegistration;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ShellViewModel"/> class on the Here tab.
	/// </summary>
	/// <param name="backNavigation">The stack of things the back button closes.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="backNavigation"/> is <see langword="null"/>.</exception>
	public ShellViewModel(IBackNavigation backNavigation)
	{
		ArgumentNullException.ThrowIfNull(backNavigation);
		this.backNavigation = backNavigation;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the tab that is shown.
	/// </summary>
	public AppTab Current { get; private set; } = AppTab.Here;

	/// <summary>
	/// Gets the view of the Account tab that is shown: the newest pushed view, or the list.
	/// </summary>
	public AccountPage Page => pushed.Count == 0 ? AccountPage.Main : pushed[^1];

	/// <summary>
	/// Gets the views pushed over the Account tab, the newest last.
	/// </summary>
	public IReadOnlyList<AccountPage> Pushed => pushed;
	#endregion

	#region Public Methods
	/// <summary>
	/// Shows a tab. Leaving the Account tab drops its pushed views, and choosing the tab that is shown again goes back to its first
	/// view, as a tab bar does.
	/// </summary>
	/// <param name="tab">The tab to show.</param>
	public void Select(AppTab tab)
	{
		var changed = tab != Current || pushed.Count > 0;
		Current = tab;
		pushed.Clear();
		if (changed)
		{
			Apply();
		}
	}

	/// <summary>
	/// Pushes a view over the Account tab and shows that tab.
	/// </summary>
	/// <param name="page">The view to push; <see cref="AccountPage.Main"/> is the list itself and is not pushed.</param>
	public void Push(AccountPage page)
	{
		if (page == AccountPage.Main)
		{
			return;
		}

		if (Current != AppTab.Account)
		{
			Current = AppTab.Account;
			pushed.Clear();
		}

		pushed.Add(page);
		Apply();
	}

	/// <summary>
	/// Does what the back button does inside the shell: pops the newest pushed view, or else returns to Here from another tab.
	/// </summary>
	/// <returns><see langword="true"/> when something changed; <see langword="false"/> at Here with nothing pushed.</returns>
	public bool GoBack()
	{
		if (Current == AppTab.Account && pushed.Count > 0)
		{
			pushed.RemoveAt(pushed.Count - 1);
		}
		else if (Current != AppTab.Here)
		{
			Current = AppTab.Here;
		}
		else
		{
			return false;
		}

		Apply();
		return true;
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		backRegistration?.Dispose();
		backRegistration = null;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Brings the entry on the back stack in line with the state and tells the components.
	/// </summary>
	private void Apply()
	{
		var needsEntry = Current != AppTab.Here || pushed.Count > 0;
		if (needsEntry && backRegistration is null)
		{
			backRegistration = backNavigation.Register(OnBack);
		}
		else if (!needsEntry && backRegistration is not null)
		{
			backRegistration.Dispose();
			backRegistration = null;
		}

		NotifyChanged();
	}

	/// <summary>
	/// Handles the back button. The stack removed the entry before calling, so <see cref="GoBack"/> makes a new one when the state still needs it.
	/// </summary>
	private void OnBack()
	{
		backRegistration = null;
		_ = GoBack();
	}
	#endregion
}
