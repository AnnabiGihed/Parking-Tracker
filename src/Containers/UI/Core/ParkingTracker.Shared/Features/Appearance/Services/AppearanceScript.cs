using Microsoft.JSInterop;

namespace ParkingTracker.Shared.Features.Appearance.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The typed face of <c>wwwroot/js/appearance.js</c>: sets or removes the <c>data-theme</c> attribute of the page, which
///              <c>style.css</c> reads to choose the light or the dark values of the design tokens. It imports the module on first use
///              and releases it on disposal. It also sets the <c>lang</c> attribute of the page to the language of the app.
/// </summary>
public sealed class AppearanceScript : IAsyncDisposable, IDisposable
{
	#region Constants
	/// <summary>
	/// The address of the appearance module inside the Razor class library.
	/// </summary>
	public const string ModulePath = "./_content/ParkingTracker.Shared/js/appearance.js";
	#endregion

	#region Fields
	/// <summary>
	/// The JavaScript runtime that imports the module.
	/// </summary>
	private readonly IJSRuntime runtime;

	/// <summary>
	/// The imported module, or <see langword="null"/> before the first call and after disposal.
	/// </summary>
	private IJSObjectReference? module;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AppearanceScript"/> class.
	/// </summary>
	/// <param name="runtime">The JavaScript runtime.</param>
	public AppearanceScript(IJSRuntime runtime)
	{
		this.runtime = runtime;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Puts the theme on the page.
	/// </summary>
	/// <param name="themeName"><c>light</c> or <c>dark</c>, or <see langword="null"/> to follow the phone.</param>
	/// <returns>A task that completes when the page was changed.</returns>
	public async ValueTask ApplyAsync(string? themeName)
	{
#pragma warning disable BL0016 // MainLayout handles a failed theme update and keeps the device theme. Gihed Annabi, 2026-12-09.
		module ??= await runtime.InvokeAsync<IJSObjectReference>("import", ModulePath).ConfigureAwait(false);
		await module.InvokeVoidAsync("apply", themeName).ConfigureAwait(false);
#pragma warning restore BL0016
	}

	/// <summary>
	/// Puts the language on the page.
	/// </summary>
	/// <param name="languageCode">The two-letter code: <c>en</c>, <c>fr</c> or <c>nl</c>.</param>
	/// <returns>A task that completes when the page was changed.</returns>
	public async ValueTask SetLanguageAsync(string languageCode)
	{
#pragma warning disable BL0016 // MainLayout handles a failed update and keeps the attribute as it was. Gihed Annabi, 2026-12-10.
		module ??= await runtime.InvokeAsync<IJSObjectReference>("import", ModulePath).ConfigureAwait(false);
		await module.InvokeVoidAsync("setLang", languageCode).ConfigureAwait(false);
#pragma warning restore BL0016
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		// The module reference belongs to the page, which is released with the app; a container that disposes synchronously only drops it.
		module = null;
	}
	#endregion

	#region IAsyncDisposable Implementation
	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		if (module is null)
		{
			return;
		}

		var released = module;
		module = null;
		try
		{
			await released.DisposeAsync().ConfigureAwait(false);
		}
		catch (JSDisconnectedException)
		{
			// The page is gone, so there is nothing left to release.
		}
	}
	#endregion
}
