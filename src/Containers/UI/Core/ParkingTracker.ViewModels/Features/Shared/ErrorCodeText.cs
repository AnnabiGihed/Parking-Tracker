using System.Globalization;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes an error for a form or a status line in the language of the phone, from its code (ADR-0044). The message of an error is English wording for the log and for the API; it is shown only for the codes whose message already comes from a resource file (the account, the card scan, the spot search and the unavailable reference data), never for a rule of the Domain or a failure of a source.
/// </summary>
public static class ErrorCodeText
{
	#region Static Instances
	/// <summary>
	/// The code prefixes whose messages are written from resource files by the Application layer.
	/// </summary>
	private static readonly string[] LocalisedPrefixes = ["Account.", "CardScan.", "SpotSearch."];
	#endregion

	#region Public Methods
	/// <summary>
	/// Writes an error in the current language.
	/// </summary>
	/// <param name="error">The error.</param>
	/// <returns>The text of the code when it has one, the message when it comes from a resource file, otherwise a general text with the reason that the code stands for.</returns>
	public static string Of(Error error)
	{
		ArgumentNullException.ThrowIfNull(error);
		var text = ErrorCodeTexts.ResourceManager.GetString(error.Code, CultureInfo.CurrentUICulture);
		if (text is not null)
		{
			return text;
		}

		return IsWrittenFromResources(error.Code)
			? error.Message
			: ResourceText.Format(ErrorCodeTexts.Unexpected, MapFailureTexts.Reason(error.Code));
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Tells whether the message of an error with this code is written from a resource file: the account, the card scan and the spot search, and the one reference data error that is.
	/// </summary>
	/// <param name="code">The error code.</param>
	/// <returns><see langword="true"/> when the message can be shown as it is.</returns>
	private static bool IsWrittenFromResources(string code)
	{
		return string.Equals(code, AccountErrors.ReferenceDataUnavailableCode, StringComparison.Ordinal)
			|| LocalisedPrefixes.Any(prefix => code.StartsWith(prefix, StringComparison.Ordinal));
	}
	#endregion
}
