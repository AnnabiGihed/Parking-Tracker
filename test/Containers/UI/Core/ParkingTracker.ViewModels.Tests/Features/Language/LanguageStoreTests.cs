using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="LanguageStore"/>: the language is kept as its bare two-letter code under <c>pt.language</c>, which
///              the Android host reads before the app is built, and a value that is not an offered language reads as nothing kept.
/// </summary>
public sealed class LanguageStoreTests
{
	#region Test Infrastructure
	/// <summary>
	/// The plain storage in memory.
	/// </summary>
	private readonly InMemoryKeyValueStorage storage = new();
	#endregion

	#region Read And Save Tests
	/// <summary>
	/// Verifies that a saved language is written as its bare code under the key and read back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_ThenRead_ShouldWriteTheBareCodeAndReadItBack()
	{
		var store = new LanguageStore(storage);

		await store.SaveAsync(AppLanguage.Dutch);

		storage.Values[SettingsJson.LanguageKey].Should().Be("nl");
		SettingsJson.LanguageKey.Should().Be("pt.language");
		(await store.ReadAsync()).Should().Be(AppLanguage.Dutch);
	}

	/// <summary>
	/// Verifies that nothing kept, or a value that is not an offered language, reads as nothing.
	/// </summary>
	/// <param name="value">The stored value, or <see langword="null"/> for none.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("de")]
	[InlineData("{\"language\":\"nl\"}")]
	public async Task Read_NothingOrUnknownKept_ShouldGiveNull(string? value)
	{
		if (value is not null)
		{
			storage.Values[SettingsJson.LanguageKey] = value;
		}

		(await new LanguageStore(storage).ReadAsync()).Should().BeNull();
	}

	/// <summary>
	/// Verifies that missing arguments are rejected.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task NullArguments_ShouldThrowArgumentNullException()
	{
		var noStorage = () => new LanguageStore(null!); // null on purpose: proves the guard clause rejects it
		var noLanguage = () => new LanguageStore(storage).SaveAsync(null!); // null on purpose: proves the guard clause rejects it

		noStorage.Should().Throw<ArgumentNullException>();
		await noLanguage.Should().ThrowAsync<ArgumentNullException>();
	}
	#endregion
}
