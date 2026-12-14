using System.Globalization;
using System.Reflection;
using Xunit.Sdk;

namespace ParkingTracker.Application.Tests;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Runs every test of the assembly with English as the UI language, so that the tests of texts written for the current UI
///              culture give the same result whatever the language of the machine, and puts the culture back afterwards. Applied once to
///              the assembly.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class EnglishUiCultureAttribute : BeforeAfterTestAttribute
{
	#region Fields
	/// <summary>
	/// The UI culture of the thread before the test.
	/// </summary>
	private CultureInfo? original;
	#endregion

	#region Overrides
	/// <inheritdoc />
	public override void Before(MethodInfo methodUnderTest)
	{
		original = CultureInfo.CurrentUICulture;
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
	}

	/// <inheritdoc />
	public override void After(MethodInfo methodUnderTest)
	{
		if (original is not null)
		{
			CultureInfo.CurrentUICulture = original;
		}
	}
	#endregion
}
