// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The contract of <see cref="IConfigArchiveStore"/>: one history per device key and source, listed newest first, and a new version only when the hash or the text differs from the latest one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigArchiveStoreContractTests
{
	private const string HASH_ONE = "1111111111111111111111111111111111111111111111111111111111111111";

	private const string HASH_TWO = "2222222222222222222222222222222222222222222222222222222222222222";

	// An id of the form a commit id has, which no store has given out.
	private const string UNKNOWN_VERSION_ID = "0000000000000000000000000000000000000000";

	private readonly InMemoryConfigArchiveStore _store = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task AddAsync_OfTheFirstEntry_AddsAVersionThatCanBeRead()
	{
		// Arrange
		ConfigArchiveEntry entry = Entry();

		// Act
		ConfigArchiveAddResult result = await _store.AddAsync(entry, Ct);

		// Assert
		Assert.Equal(ConfigArchiveAddStatus.Added, result.Status);
		ConfigArchiveVersion expected = new() { VersionId = result.VersionId, Entry = entry };
		Assert.Equal(expected, await _store.GetAsync(result.VersionId, Ct));
		Assert.Equal(expected, await _store.GetLatestAsync("cmdb-100", ConfigSource.Running, Ct));
	}

	[Fact]
	public async Task AddAsync_OfTheSameHashAndTextAgain_AddsNothing()
	{
		// Arrange
		ConfigArchiveAddResult first = await _store.AddAsync(Entry(), Ct);

		// Act: a later capture of the same configuration.
		ConfigArchiveAddResult second = await _store.AddAsync(Entry() with { CapturedAt = Entry().CapturedAt.AddHours(1) }, Ct);

		// Assert
		Assert.Equal(ConfigArchiveAddStatus.Unchanged, second.Status);
		Assert.Equal(first.VersionId, second.VersionId);
		ConfigArchiveVersion version = Assert.Single(await _store.ListAsync("cmdb-100", ConfigSource.Running, 10, Ct));
		Assert.Equal(Entry().CapturedAt, version.Entry.CapturedAt);
	}

	[Theory]
	[InlineData("hostname edge-1", HASH_TWO)]
	[InlineData("hostname edge-9", HASH_ONE)]
	public async Task AddAsync_WhenTheHashOrTheTextDiffers_AddsAVersion(string text, string hash)
	{
		// Arrange
		ConfigArchiveAddResult first = await _store.AddAsync(Entry(), Ct);

		// Act
		ConfigArchiveAddResult second = await _store.AddAsync(Entry(text, hash), Ct);

		// Assert
		Assert.Equal(ConfigArchiveAddStatus.Added, second.Status);
		Assert.NotEqual(first.VersionId, second.VersionId);
	}

	[Fact]
	public async Task AddAsync_OfAnEarlierContentAfterAChange_AddsAVersion()
	{
		// Arrange
		_ = await _store.AddAsync(Entry(), Ct);
		_ = await _store.AddAsync(Entry("hostname edge-9", HASH_TWO), Ct);

		// Act
		ConfigArchiveAddResult third = await _store.AddAsync(Entry(), Ct);

		// Assert
		Assert.Equal(ConfigArchiveAddStatus.Added, third.Status);
		Assert.Equal(3, (await _store.ListAsync("cmdb-100", ConfigSource.Running, 10, Ct)).Count);
	}

	[Fact]
	public async Task ListAsync_OfSeveralVersions_ReturnsTheNewestFirstAndAtMostTheGivenNumber()
	{
		// Arrange
		_ = await _store.AddAsync(Entry("hostname one", HASH_ONE), Ct);
		ConfigArchiveAddResult second = await _store.AddAsync(Entry("hostname two", HASH_ONE), Ct);
		ConfigArchiveAddResult third = await _store.AddAsync(Entry("hostname three", HASH_ONE), Ct);

		// Act
		IReadOnlyList<ConfigArchiveVersion> versions = await _store.ListAsync("cmdb-100", ConfigSource.Running, 2, Ct);

		// Assert
		Assert.Equal([third.VersionId, second.VersionId], versions.Select(static version => version.VersionId));
	}

	[Fact]
	public async Task GetLatestAsync_OfAnotherSourceOrDevice_DoesNotSeeTheVersion()
	{
		// Arrange
		_ = await _store.AddAsync(Entry(), Ct);

		// Act
		ConfigArchiveVersion? otherSource = await _store.GetLatestAsync("cmdb-100", ConfigSource.Startup, Ct);
		ConfigArchiveVersion? otherDevice = await _store.GetLatestAsync("cmdb-200", ConfigSource.Running, Ct);

		// Assert
		Assert.Null(otherSource);
		Assert.Null(otherDevice);
		Assert.Empty(await _store.ListAsync("cmdb-200", ConfigSource.Running, 10, Ct));
	}

	[Fact]
	public async Task GetAsync_OfAnUnknownVersion_ReturnsNull()
	{
		// Arrange
		_ = await _store.AddAsync(Entry(), Ct);

		// Act
		ConfigArchiveVersion? version = await _store.GetAsync(UNKNOWN_VERSION_ID, Ct);

		// Assert
		Assert.Null(version);
	}

	[Fact]
	public async Task ListDevicesAsync_AfterAdds_NamesEachDeviceOnce()
	{
		// Arrange
		_ = await _store.AddAsync(Entry(), Ct);
		_ = await _store.AddAsync(Entry() with { Source = ConfigSource.Startup }, Ct);
		_ = await _store.AddAsync(Entry() with { DeviceKey = "cmdb-200" }, Ct);

		// Act
		IReadOnlyList<string> devices = await _store.ListDevicesAsync(Ct);

		// Assert
		Assert.Equal(["cmdb-100", "cmdb-200"], devices.Order(StringComparer.Ordinal));
	}

	private static ConfigArchiveEntry Entry(string text = "hostname edge-1", string hash = HASH_ONE) => new()
	{
		DeviceKey = "cmdb-100",
		Name = "edge-1",
		Source = ConfigSource.Running,
		DeviceType = "cisco_ios",
		Text = text,
		Sha256 = hash,
		CapturedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
	};
}
