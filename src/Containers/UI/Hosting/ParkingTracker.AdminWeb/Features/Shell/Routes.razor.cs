using Microsoft.AspNetCore.Components;
using ParkingTracker.AdminWeb.Features.Authentication;

namespace ParkingTracker.AdminWeb.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The interactive root of the admin app: the router with the policy check of every page and the shell layout. It keeps
///              the visitor's address from the first request for the rest of the circuit (so every call of the circuit forwards it to
///              the API) and offers the sign-out form its antiforgery token as a cascading value.
/// </summary>
public sealed partial class Routes : ComponentBase
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the address of the visitor of this circuit.
	/// </summary>
	[Inject]
	private VisitorAddress Visitor { get; set; } = default!;
	#endregion

	#region Parameters
	/// <summary>
	/// Gets or sets the address of the visitor, read from the request that opened the page.
	/// </summary>
	[Parameter]
	public string? ClientAddress { get; set; }

	/// <summary>
	/// Gets or sets the name of the form field of the antiforgery token.
	/// </summary>
	[Parameter]
	public string AntiforgeryFieldName { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the antiforgery token of the sign-out form.
	/// </summary>
	[Parameter]
	public string AntiforgeryToken { get; set; } = string.Empty;
	#endregion

	#region Fields
	/// <summary>
	/// The values of the sign-out form, cascaded to the layout.
	/// </summary>
	private SignOutForm signOutForm = new(string.Empty, string.Empty);
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override void OnParametersSet()
	{
		Visitor.Capture(ClientAddress);
		signOutForm = new SignOutForm(AntiforgeryFieldName, AntiforgeryToken);
	}
	#endregion
}
