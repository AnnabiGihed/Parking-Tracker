using System.Net;

namespace ParkingTracker.AdminWeb.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The address of the visitor whose work a scope serves, which the admin app forwards to the API in X-Forwarded-For so that
///              the API's per-address limits count per visitor. A request scope reads it from its HTTP context. A circuit has no HTTP
///              context after it starts, so the root component captures the address at the first request and sets it here.
/// </summary>
public sealed class VisitorAddress
{
	#region Fields
	/// <summary>
	/// Gives the HTTP context of a request scope.
	/// </summary>
	private readonly IHttpContextAccessor accessor;

	/// <summary>
	/// The address set by the root component of a circuit.
	/// </summary>
	private string? captured;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the address: the one captured for the circuit, else the one of the current request, else <see langword="null"/>.
	/// </summary>
	public string? Current => captured ?? From(accessor.HttpContext);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VisitorAddress"/> class.
	/// </summary>
	/// <param name="accessor">Gives the HTTP context of a request scope.</param>
	public VisitorAddress(IHttpContextAccessor accessor)
	{
		this.accessor = accessor;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the client address of a request after the forwarded headers were applied.
	/// </summary>
	/// <param name="context">The HTTP context, or <see langword="null"/>.</param>
	/// <returns>The address as text, an IPv4-mapped IPv6 address as IPv4, or <see langword="null"/> when there is none.</returns>
	public static string? From(HttpContext? context)
	{
		var address = context?.Connection.RemoteIpAddress;
		if (address is null)
		{
			return null;
		}

		return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
	}

	/// <summary>
	/// Keeps the address of the visitor for the rest of the scope.
	/// </summary>
	/// <param name="address">The address as text, or <see langword="null"/> or empty for none.</param>
	public void Capture(string? address)
	{
		captured = IPAddress.TryParse(address, out var parsed) ? parsed.ToString() : null;
	}
	#endregion
}
