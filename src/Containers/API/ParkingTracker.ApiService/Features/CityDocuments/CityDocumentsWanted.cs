using System.Security.Claims;
using ParkingTracker.ApiService.Features.Authentication.Admin;
using ParkingTracker.Backend.Application.Features.CityDocuments.Queries.GetWantedCityDocuments;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The City documents the server asks a caller's phone for (ADR-0053), for the answer of client-config. Only an account on
///              the admin allow-list is ever asked, and that check comes first, so other accounts cost no other read. A failure is
///              logged and asks for nothing, because client-config must answer whatever happens to this optional part.
/// </summary>
public sealed partial class CityDocumentsWanted
{
	#region Fields
	/// <summary>
	/// The allow-list check.
	/// </summary>
	private readonly AdminAllowListCheck check;

	/// <summary>
	/// Sends the query.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<CityDocumentsWanted> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentsWanted"/> class.
	/// </summary>
	/// <param name="check">The allow-list check.</param>
	/// <param name="sender">Sends the query.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CityDocumentsWanted(AdminAllowListCheck check, ISender sender, ILogger<CityDocumentsWanted> logger)
	{
		ArgumentNullException.ThrowIfNull(check);
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(logger);
		this.check = check;
		this.sender = sender;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Lists the documents to ask the caller's phone for.
	/// </summary>
	/// <param name="user">The caller.</param>
	/// <param name="cancellationToken">Cancels the reads.</param>
	/// <returns>The addresses, or <see langword="null"/> when nothing is asked.</returns>
	public async Task<IReadOnlyList<string>?> FindAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
	{
		try
		{
			if (!await check.IsAllowListedAsync(user, cancellationToken).ConfigureAwait(false))
			{
				return null;
			}

			var wanted = await sender.Send(new GetWantedCityDocumentsQuery(), cancellationToken).ConfigureAwait(false);
			return wanted.IsSuccess && wanted.Value.Count > 0 ? wanted.Value : null;
		}
#pragma warning disable CA1031 // The list is an optional part of client-config, which every app needs; only a cancel by the caller passes.
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
		{
			LogLookupFailed(logger, exception);
			return null;
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a lookup that failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "The City documents to ask for could not be read; none are asked for")]
	private static partial void LogLookupFailed(ILogger logger, Exception exception);
	#endregion
}
