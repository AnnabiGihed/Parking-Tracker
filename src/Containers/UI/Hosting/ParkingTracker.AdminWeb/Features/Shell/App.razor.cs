using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using ParkingTracker.AdminWeb.Features.Authentication;

namespace ParkingTracker.AdminWeb.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The static root of the admin app: the HTML shell and the one place where the HTTP request is at hand. It hands the
///              interactive <see cref="Routes"/> what a circuit cannot read later: the visitor's address (for X-Forwarded-For to the API)
///              and the antiforgery token of the sign-out form. The interactive part starts without prerendering, so a page loads its
///              data once, in the circuit. No script is inline, so the content security policy needs no exception.
/// </summary>
public sealed partial class App : ComponentBase
{
	#region Static Instances
	/// <summary>
	/// The render mode of the routes: interactive on the server, without prerendering.
	/// </summary>
	private static readonly InteractiveServerRenderMode InteractiveRenderMode = new(prerender: false);
	#endregion

	#region Injected Services
	/// <summary>
	/// Gets or sets the antiforgery service.
	/// </summary>
	[Inject]
	private IAntiforgery Antiforgery { get; set; } = default!;
	#endregion

	#region Parameters
	/// <summary>
	/// Gets or sets the HTTP context of the request that renders the shell.
	/// </summary>
	[CascadingParameter]
	private HttpContext? HttpContext { get; set; }
	#endregion

	#region Fields
	/// <summary>
	/// The address of the visitor.
	/// </summary>
	private string? clientAddress;

	/// <summary>
	/// The name of the form field of the antiforgery token.
	/// </summary>
	private string antiforgeryFieldName = string.Empty;

	/// <summary>
	/// The antiforgery token of the sign-out form.
	/// </summary>
	private string antiforgeryToken = string.Empty;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override void OnInitialized()
	{
		if (HttpContext is null)
		{
			return;
		}

		clientAddress = VisitorAddress.From(HttpContext);
		var tokens = Antiforgery.GetAndStoreTokens(HttpContext);
		antiforgeryFieldName = tokens.FormFieldName;
		antiforgeryToken = tokens.RequestToken ?? string.Empty;
	}
	#endregion
}
