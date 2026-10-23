// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.State;

public sealed partial class ConfigurationDeviceInventorySourceTests
{
	// A provider that is reloaded by hand: Replace swaps what the next load reads, IConfigurationRoot.Reload runs the load. No file, no watcher, no clock.
	private sealed class ManualProvider(IEnumerable<(string Key, string? Value)> initial) : ConfigurationProvider, IConfigurationSource
	{
		private List<(string Key, string? Value)> _values = [.. initial];

		public void Replace(IEnumerable<(string Key, string? Value)> values) => _values = [.. values];

		public override void Load() => Data = _values.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.OrdinalIgnoreCase);

		public IConfigurationProvider Build(IConfigurationBuilder builder) => this;
	}

	private static (IConfigurationRoot Root, ManualProvider Provider) ManualConfig(IEnumerable<(string Key, string? Value)> initial)
	{
		ManualProvider provider = new(initial);
		IConfigurationRoot root = new ConfigurationBuilder().Add(provider).Build();
		return (root, provider);
	}

	#region Reload

	/// <summary>
	/// Verifies that the section is read again on every call: after the configuration was reloaded by hand, the next listing has the new devices and none of the old ones, and a source that was created before the reload is the
	/// one that lists them.
	/// </summary>
	[Fact]
	public async Task ListAsync_AfterTheConfigurationWasReloaded_ListsTheNewDevices()
	{
		// Arrange
		(IConfigurationRoot root, ManualProvider provider) = ManualConfig([.. Minimal(0, "old-1", "10.0.0.1"), .. Minimal(1, "old-2", "10.0.0.2")]);
		ConfigurationDeviceInventorySource source = NewSource(root);
		List<DeviceInventoryEntry> before = await ReadAllAsync(source, Ct);

		// Act
		provider.Replace([.. Minimal(0, "new-1", "10.1.0.1"), .. Minimal(1, "new-2", "10.1.0.2"), .. Minimal(2, "new-3", "10.1.0.3")]);
		root.Reload();
		List<DeviceInventoryEntry> after = await ReadAllAsync(source, Ct);

		// Assert
		Assert.Equal(["old-1", "old-2"], before.Select(static entry => entry.Name));
		Assert.Equal(["new-1", "new-2", "new-3"], after.Select(static entry => entry.Name));
		Assert.Equal("10.1.0.3", after[2].Host);
	}

	/// <summary>
	/// Verifies that a configuration that was reloaded into something that is not valid refuses the next listing, so a bad edit is not hidden by the devices that were listed before it.
	/// </summary>
	[Fact]
	public async Task ListAsync_AfterTheConfigurationWasReloadedWithAnInvalidEntry_RefusesTheListing()
	{
		// Arrange
		(IConfigurationRoot root, ManualProvider provider) = ManualConfig(Minimal(0, "old-1", "10.0.0.1"));
		ConfigurationDeviceInventorySource source = NewSource(root);
		List<DeviceInventoryEntry> before = await ReadAllAsync(source, Ct);

		// Act
		provider.Replace(Entry(0, ("Name", "new-1"), ("Host", "10.1.0.1"), ("Password", "hunter2-value")));
		root.Reload();

		// Assert
		Assert.Equal("old-1", Assert.Single(before).Name);
		InvalidDataException failure = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAllAsync(source, Ct));
		Assert.Equal(WRONG_SHAPE, failure.Message);
	}

	/// <summary>
	/// Verifies that a listing that was refused does not make the next one fail: once the configuration was reloaded into something that is valid, the next listing has the devices, and the refusal is not remembered.
	/// </summary>
	[Fact]
	public async Task ListAsync_AfterARefusedListing_ListsTheDevicesOfTheNextReload()
	{
		// Arrange
		(IConfigurationRoot root, ManualProvider provider) = ManualConfig(Entry(0, ("Name", "bad-1"), ("Host", "10.0.0.1"), ("Password", "hunter2-value")));
		ConfigurationDeviceInventorySource source = NewSource(root);
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAllAsync(source, Ct));

		// Act
		provider.Replace([.. Minimal(0, "good-1", "10.1.0.1"), .. Minimal(1, "good-2", "10.1.0.2")]);
		root.Reload();
		List<DeviceInventoryEntry> after = await ReadAllAsync(source, Ct);

		// Assert
		Assert.Equal(["good-1", "good-2"], after.Select(static entry => entry.Name));
	}

	/// <summary>
	/// Verifies that a listing is a snapshot taken when the enumeration starts: a reload that happens after the first entry was returned does not change the entries that follow.
	/// </summary>
	[Fact]
	public async Task ListAsync_ReloadedWhileEnumerating_KeepsTheListOfTheStart()
	{
		// Arrange
		(IConfigurationRoot root, ManualProvider provider) = ManualConfig([.. Minimal(0, "old-1", "10.0.0.1"), .. Minimal(1, "old-2", "10.0.0.2"), .. Minimal(2, "old-3", "10.0.0.3")]);
		await using IAsyncEnumerator<DeviceInventoryEntry> enumerator = NewSource(root).ListAsync(Ct).GetAsyncEnumerator(Ct);
		List<string> names = [];

		// Act
		Assert.True(await enumerator.MoveNextAsync());
		names.Add(enumerator.Current.Name);
		provider.Replace([.. Minimal(0, "new-1", "10.1.0.1"), .. Minimal(1, "new-2", "10.1.0.2")]);
		root.Reload();
		while (await enumerator.MoveNextAsync())
		{
			names.Add(enumerator.Current.Name);
		}

		// Assert
		Assert.Equal(["old-1", "old-2", "old-3"], names);
	}

	#endregion
}
