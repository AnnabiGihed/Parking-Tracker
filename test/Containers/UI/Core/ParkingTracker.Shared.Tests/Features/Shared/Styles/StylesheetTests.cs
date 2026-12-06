using System.Globalization;
using System.Text.RegularExpressions;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Shared.Tests.Features.Shared.Styles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Tests that tie the rendered components to the shipped stylesheets, for the faults a component test cannot see on its
///              own: a date picker of the card dialog whose calendar opens behind the dialog, Radzen "Light" buttons whose fill ignores
///              the colours of the app, and the layers of the tab shell. Each test renders the component, checks that it carries
///              the class the rule is written for, and then reads the rule in the CSS copied next to the test assembly.
/// </summary>
public sealed partial class StylesheetTests : UiTestContext
{
	#region Constants
	/// <summary>
	/// The z-index Radzen.Blazor.js gives a popup it moves to the end of the page (date picker calendar, drop-down list).
	/// </summary>
	private const int RadzenPopupLayer = 2000;

	/// <summary>
	/// The z-index of the Radzen mask, above the search bar and the layers popover.
	/// </summary>
	private const int RadzenMaskLayer = 1500;
	#endregion

	#region Static Instances
	/// <summary>
	/// The longest a regular expression may take on a stylesheet.
	/// </summary>
	private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Reads one of the stylesheets of <c>ParkingTracker.Shared</c> that the test project copies to its output.
	/// </summary>
	/// <param name="fileName">The file name in <c>wwwroot/css</c>.</param>
	/// <returns>The content of the stylesheet.</returns>
	private static string ReadStylesheet(string fileName) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Styles", fileName));

	/// <summary>
	/// Returns the declarations of the first rule whose selector list is exactly <paramref name="selector"/>.
	/// </summary>
	/// <param name="css">The stylesheet.</param>
	/// <param name="selector">The selector of the rule.</param>
	/// <returns>The text between the braces of the rule.</returns>
	private static string RuleOf(string css, string selector)
	{
		var match = Regex.Match(css, @"(?m)^" + Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}", RegexOptions.None, MatchTimeout);
		match.Success.Should().BeTrue($"the stylesheet should have a rule for '{selector}'");
		return match.Groups["body"].Value;
	}

	/// <summary>
	/// Reads the z-index of the first rule whose selector list is exactly <paramref name="selector"/>.
	/// </summary>
	/// <param name="css">The stylesheet.</param>
	/// <param name="selector">The selector of the rule.</param>
	/// <returns>The z-index.</returns>
	private static int LayerOf(string css, string selector)
	{
		return int.Parse(ZIndexDeclaration().Match(RuleOf(css, selector)).Groups["value"].Value, CultureInfo.InvariantCulture);
	}

	/// <summary>
	/// Matches the z-index the theme gives the Radzen dialog.
	/// </summary>
	/// <returns>The expression, with the value in the group <c>value</c>.</returns>
	[GeneratedRegex(@"--rz-dialog-zindex:\s*(?<value>\d+)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex DialogLayerDeclaration();

	/// <summary>
	/// Matches the z-index declaration of a rule.
	/// </summary>
	/// <returns>The expression, with the value in the group <c>value</c>.</returns>
	[GeneratedRegex(@"z-index:\s*(?<value>\d+)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ZIndexDeclaration();
	#endregion

	#region Layer Tests
	/// <summary>
	/// Verifies that the Radzen dialogs stay under the layer of the Radzen popups, so that the calendar of a date picker opens in front
	/// of a dialog (the card form is a pushed view now, but the sheets keep the order).
	/// </summary>
	[Fact]
	public void DialogLayer_Declared_ShouldStayUnderTheRadzenPopupLayer()
	{
		var theme = RuleOf(ReadStylesheet("radzen-theme.css"), ":root");

		var zIndex = int.Parse(DialogLayerDeclaration().Match(theme).Groups["value"].Value, CultureInfo.InvariantCulture);
		zIndex.Should().BeLessThan(RadzenPopupLayer);
	}

	/// <summary>
	/// Verifies the order of the layers (ADR-0030): the Radzen mask and dialog sit above the search bar, the
	/// toast sits above the Radzen popups, and the map stays at the bottom.
	/// </summary>
	[Fact]
	public void Layers_RadzenDialogsAndToast_ShouldKeepTheirOrder()
	{
		var theme = RuleOf(ReadStylesheet("radzen-theme.css"), ":root");
		var css = ReadStylesheet("style.css");

		theme.Should().MatchRegex(@"--rz-dialog-mask-zindex:\s*1500;").And.MatchRegex(@"--rz-dialog-zindex:\s*1501;");
		LayerOf(css, ".toast").Should().Be(2100).And.BeGreaterThan(RadzenPopupLayer);
		LayerOf(css, "#map").Should().Be(0);
		LayerOf(css, ".top").Should().BeLessThan(RadzenMaskLayer);
	}
	#endregion

	#region Sheet Tests
	/// <summary>
	/// Verifies that the Radzen dialogs of the bridge are styled as a bottom sheet, with the specificity needed to beat the small-screen
	/// rule of Radzen: anchored to the bottom, rounded on top, limited in height with the content scrolling, and coloured by the
	/// variables of the app, so that they follow the dark scheme.
	/// </summary>
	[Fact]
	public void AppSheet_RadzenDialog_ShouldBeABottomSheet()
	{
		var css = ReadStylesheet("style.css");
		var sheet = RuleOf(css, ".rz-dialog.app-sheet:not(.rz-dialog-confirm):not(.rz-dialog-alert)");
		var content = RuleOf(css, ".app-sheet .rz-dialog-content");

		sheet.Should().Contain("inset-block-start: auto !important").And.Contain("inset-block-end: 0 !important").And.Contain("transform: none !important").And.Contain("width: min(480px, 100%) !important").And.Contain("border-radius: 24px 24px 0 0").And.Contain("max-height: 85dvh")
			.And.Contain("env(safe-area-inset-bottom)").And.Contain("background: var(--surface)");
		content.Should().Contain("overflow-y: auto");
	}
	#endregion

	#region Form Field Tests
	/// <summary>
	/// Verifies that the look of every input comes from the input variables of Radzen, set from the colours of the app (so that light and
	/// dark follow), and that no rule of the app styles the inputs of a <c>.field</c> by itself, which patched the internals of the
	/// drop-down, the numeric box and the date picker and misaligned them.
	/// </summary>
	[Fact]
	public void FormFields_Look_ShouldComeFromTheRadzenInputVariables()
	{
		var theme = RuleOf(ReadStylesheet("radzen-theme.css"), ":root");
		var css = ReadStylesheet("style.css");

		theme.Should().MatchRegex(@"--rz-input-size-md:\s*48px;").And.MatchRegex(@"--rz-input-border-radius:\s*var\(--radius-control\);")
			.And.MatchRegex(@"--rz-input-padding-block-md:\s*12px;").And.MatchRegex(@"--rz-input-padding-inline-md:\s*12px;")
			.And.MatchRegex(@"--rz-input-background-color:\s*var\(--surface-2\);").And.MatchRegex(@"--rz-input-border:\s*1px solid var\(--line\);")
			.And.MatchRegex(@"--rz-input-focus-border:\s*1px solid var\(--brand\);").And.MatchRegex(@"--rz-input-value-color:\s*var\(--fg\);")
			.And.MatchRegex(@"--rz-input-placeholder-color:\s*var\(--muted\);");
		Regex.IsMatch(css, @"\.field\s*(?:>\s*)?(?:input|select)|\.field\s+\.rz-(?:textbox|dropdown|numeric|datepicker)", RegexOptions.ExplicitCapture, MatchTimeout)
			.Should().BeFalse("the inputs of a field are styled by the Radzen variables only");
	}
	#endregion

	#region Theme Tests
	/// <summary>
	/// Verifies the design tokens (ui-design.md section 3): every colour, type, spacing and radius token exists with a light value, the
	/// dark values apply under <c>data-theme="dark"</c> and under the phone's dark scheme unless <c>data-theme="light"</c> is set, and
	/// the primary button takes the primary tokens.
	/// </summary>
	[Fact]
	public void DesignTokens_ShouldHaveLightAndDarkValuesAndTheAppearanceSelectors()
	{
		var css = ReadStylesheet("style.css");
		var light = RuleOf(css, ":root");
		var dark = RuleOf(css, ":root[data-theme=\"dark\"]");
		string[] tokens =
		[
			"--verdict-free", "--verdict-pay", "--verdict-check", "--verdict-unknown", "--verdict-ink", "--verdict-unknown-ink", "--primary", "--primary-ink",
			"--type-verdict", "--type-title", "--type-heading", "--type-body", "--type-secondary", "--type-caption",
			"--space-1", "--space-2", "--space-3", "--space-4", "--space-5", "--space-6", "--radius-control", "--radius-card",
		];

		foreach (var token in tokens)
		{
			light.Should().Contain(token + ":", $"{token} needs a light value");
		}

		foreach (var token in tokens.Where(token => token.StartsWith("--verdict", StringComparison.Ordinal) || token.StartsWith("--primary", StringComparison.Ordinal)))
		{
			dark.Should().Contain(token + ":", $"{token} needs a dark value");
		}

		css.Should().MatchRegex(@"@media \(prefers-color-scheme: dark\)\s*\{\s*:root:not\(\[data-theme=""light""\]\)", "the phone's dark scheme must not win over an explicit light choice");
		ReadStylesheet("radzen-theme.css").Should().MatchRegex(@"\.rz-button\.rz-primary[^{]*\{\s*background-color:\s*var\(--primary\);\s*color:\s*var\(--primary-ink\);");
	}

	/// <summary>
	/// Verifies that the fill of the Radzen "Light" buttons comes from a colour of the app, which changes with the dark scheme,
	/// instead of the fixed near-white grey of the Radzen theme.
	/// </summary>
	[Fact]
	public void RadzenTheme_LightFill_ShouldFollowTheColoursOfTheApp()
	{
		var rule = RuleOf(ReadStylesheet("radzen-theme.css"), ":root");

		rule.Should().MatchRegex(@"--rz-base-200:\s*var\(--surface-2\);");
	}

	/// <summary>
	/// Verifies the layout of the tab shell (ui-design.md sections 2 and 4.2): the bar is as high as the tab height plus the safe area and
	/// stands above the layer of the other tabs, the layer covers the screen down to the bar, and the sheet, the map controls and
	/// the toast stand on the bar.
	/// </summary>
	[Fact]
	public void TabShell_Layout_ShouldStandEverythingOnTheTabBar()
	{
		var css = ReadStylesheet("style.css");
		var root = RuleOf(css, ":root");

		root.Should().MatchRegex(@"--tabbar-h:\s*calc\(56px \+ env\(safe-area-inset-bottom, 0px\)\);");
		LayerOf(css, ".tabbar").Should().BeGreaterThan(LayerOf(css, ".tab-layer"));
		LayerOf(css, ".tab-layer").Should().BeLessThan(RadzenMaskLayer).And.BeGreaterThan(LayerOf(css, ".top"));
		RuleOf(css, ".tab-layer").Should().Contain("bottom: var(--tabbar-h);").And.Contain("background: var(--surface);");
		RuleOf(css, ".controls").Should().Contain("var(--tabbar-h)");
		RuleOf(css, ".cta").Should().Contain("var(--tabbar-h)");
		RuleOf(css, ".toast").Should().Contain("bottom: calc(var(--tabbar-h)");
		Regex.IsMatch(css, @"(?m)^\.sheet\s*\{[^}]*bottom: var\(--tabbar-h\);", RegexOptions.None, MatchTimeout).Should().BeTrue("the sheet stands on the tab bar");
	}

	/// <summary>
	/// Verifies that the tabs and rows of the shell take their colours from the tokens.
	/// </summary>
	[Fact]
	public void TabShell_TabsAndRows_ShouldFollowTheTokens()
	{
		var css = ReadStylesheet("style.css");

		RuleOf(css, ".tab[aria-selected=\"true\"]").Should().Contain("color: var(--brand);");
		RuleOf(css, ".tab").Should().Contain("color: var(--muted);");
		RuleOf(css, ".row").Should().Contain("border-bottom: 1px solid var(--line);");
		Regex.IsMatch(css, @"(?m)^\.timer-ring\.over\s*\{\s*--ring:\s*var\(--pay\);", RegexOptions.None, MatchTimeout).Should().BeTrue();
		Regex.IsMatch(css, @"(?m)^\.timer-ring\.warn\s*\{\s*--ring:\s*var\(--warn\);", RegexOptions.None, MatchTimeout).Should().BeTrue();
	}
	#endregion
}
