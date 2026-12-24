// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

// The scenarios of what a store keeps and gives back.
public static partial class ConfigArchiveStoreContractScenarios
{
	private static async Task FirstEntryAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		IConfigArchiveStore store = harness.Store;
		ConfigArchiveEntry entry = Entry();

		string id = await AddVersionAsync(store, entry, cancellationToken).ConfigureAwait(false);

		Require(!string.IsNullOrWhiteSpace(id), "The id of an added version is blank.");
		RequireVersion(await store.GetAsync(id, cancellationToken).ConfigureAwait(false), id, entry, "the version read by its id");
		RequireVersion(await store.GetLatestAsync(entry.DeviceKey, entry.Source, cancellationToken).ConfigureAwait(false), id, entry, "the latest version");
		IReadOnlyList<ConfigArchiveVersion> listed = await ListAsync(store, entry, cancellationToken).ConfigureAwait(false);
		Require(listed.Count == 1, "The list of a device with one version does not hold one version.");
		RequireVersion(listed[0], id, entry, "the listed version");
		IReadOnlyList<string> devices = await store.ListDevicesAsync(cancellationToken).ConfigureAwait(false);
		Require(devices.SequenceEqual([entry.DeviceKey], StringComparer.Ordinal), "The device list does not name the one device that has a version.");
	}

	private static async Task EveryMemberAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		ConfigArchiveEntry full = Entry("hostname edge-1\r\n\tdescription Zürich 東京  \r\n!") with
		{
			Source = ConfigSource.Startup,
			IsKeyedHash = true,
			Actor = "netops",
		};
		ConfigArchiveEntry bare = Entry("hostname edge-2\n", key: "cmdb-200") with { Name = null };

		foreach (ConfigArchiveEntry entry in (ConfigArchiveEntry[])[full, bare])
		{
			string id = await AddVersionAsync(harness.Store, entry, cancellationToken).ConfigureAwait(false);

			RequireVersion(await harness.Store.GetAsync(id, cancellationToken).ConfigureAwait(false), id, entry, "a version read back");
		}
	}

	private static async Task SameContentAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		ConfigArchiveEntry first = Entry();
		string id = await AddVersionAsync(harness.Store, first, cancellationToken).ConfigureAwait(false);
		ConfigArchiveEntry later = first with { CapturedAt = first.CapturedAt.AddHours(1), Actor = "another", Name = "renamed", DeviceType = "cisco_xe" };

		ConfigArchiveAddResult second = await harness.Store.AddAsync(later, cancellationToken).ConfigureAwait(false);

		Require(second.Status == ConfigArchiveAddStatus.Unchanged, "Adding the content of the latest version again did not report it as unchanged.");
		Require(string.Equals(second.VersionId, id, StringComparison.Ordinal), "An unchanged add did not give the id of the latest version.");
		IReadOnlyList<ConfigArchiveVersion> listed = await ListAsync(harness.Store, first, cancellationToken).ConfigureAwait(false);
		Require(listed.Count == 1, "An unchanged add stored a version.");
		RequireVersion(listed[0], id, first, "the version that stayed");
	}

	private static async Task ChangedContentAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string first = await AddVersionAsync(harness.Store, Entry(), cancellationToken).ConfigureAwait(false);

		string secretOnly = await AddVersionAsync(harness.Store, Entry(hash: HASH_TWO), cancellationToken).ConfigureAwait(false);
		string textOnly = await AddVersionAsync(harness.Store, Entry("hostname edge-9", HASH_TWO), cancellationToken).ConfigureAwait(false);

		Require(new HashSet<string>([first, secretOnly, textOnly], StringComparer.Ordinal).Count == 3, "Two versions share an id.");
		Require((await ListAsync(harness.Store, Entry(), cancellationToken).ConfigureAwait(false)).Count == 3, "The list does not hold the three versions.");
	}

	private static async Task ReturnedContentAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string first = await AddVersionAsync(harness.Store, Entry(), cancellationToken).ConfigureAwait(false);
		_ = await AddVersionAsync(harness.Store, Entry("hostname edge-9", HASH_TWO), cancellationToken).ConfigureAwait(false);

		string third = await AddVersionAsync(harness.Store, Entry(), cancellationToken).ConfigureAwait(false);

		Require(!string.Equals(first, third, StringComparison.Ordinal), "A return to an earlier content was given the id of the earlier version.");
		RequireVersion(await harness.Store.GetLatestAsync("cmdb-100", ConfigSource.Running, cancellationToken).ConfigureAwait(false), third, Entry(), "the latest version");
	}

	private static async Task ListOrderAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		IConfigArchiveStore store = harness.Store;

		// The capture times run backwards, so a list ordered by them differs from one ordered by adding.
		ConfigArchiveEntry one = Entry("hostname one") with { CapturedAt = _capturedAt.AddHours(3) };
		ConfigArchiveEntry two = Entry("hostname two") with { CapturedAt = _capturedAt.AddHours(2) };
		ConfigArchiveEntry three = Entry("hostname three") with { CapturedAt = _capturedAt.AddHours(1) };
		string first = await AddVersionAsync(store, one, cancellationToken).ConfigureAwait(false);
		string second = await AddVersionAsync(store, two, cancellationToken).ConfigureAwait(false);
		string third = await AddVersionAsync(store, three, cancellationToken).ConfigureAwait(false);

		IReadOnlyList<ConfigArchiveVersion> newestTwo = await store.ListAsync("cmdb-100", ConfigSource.Running, 2, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<ConfigArchiveVersion> all = await ListAsync(store, one, cancellationToken).ConfigureAwait(false);

		RequireIds(newestTwo, [third, second], "a list of at most two");
		RequireIds(all, [third, second, first], "a list of at most ten");
		string fourth = await AddVersionAsync(store, Entry("hostname four"), cancellationToken).ConfigureAwait(false);
		RequireIds(all, [third, second, first], "a list that was read before another add");
		RequireIds(await ListAsync(store, one, cancellationToken).ConfigureAwait(false), [fourth, third, second, first], "a list read after another add");
	}

	private static async Task SeparateHistoriesAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		ConfigArchiveEntry[] entries =
		[
			Entry(),
			Entry() with { Source = ConfigSource.Startup },
			Entry(key: "CMDB-100"),
			Entry(key: "site/../edge 1"),
		];
		List<string> ids = [];
		foreach (ConfigArchiveEntry entry in entries)
		{
			ids.Add(await AddVersionAsync(harness.Store, entry, cancellationToken).ConfigureAwait(false));
		}

		Require(new HashSet<string>(ids, StringComparer.Ordinal).Count == ids.Count, "Versions of different histories share an id.");
		for (int index = 0; index < entries.Length; index++)
		{
			ConfigArchiveEntry entry = entries[index];
			RequireVersion(await harness.Store.GetAsync(ids[index], cancellationToken).ConfigureAwait(false), ids[index], entry, "a version read by its id");
			RequireVersion(await harness.Store.GetLatestAsync(entry.DeviceKey, entry.Source, cancellationToken).ConfigureAwait(false), ids[index], entry, "the latest version of one history");
			Require((await ListAsync(harness.Store, entry, cancellationToken).ConfigureAwait(false)).Count == 1, "A history holds a version of another one.");
		}
	}

	private static async Task UnknownAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		IConfigArchiveStore store = harness.Store;
		Require(await store.GetLatestAsync("cmdb-100", ConfigSource.Running, cancellationToken).ConfigureAwait(false) is null, "An empty store gives a latest version.");
		Require(await store.GetAsync(harness.UnknownVersionId, cancellationToken).ConfigureAwait(false) is null, "An empty store gives a version by an id.");
		Require((await ListAsync(store, Entry(), cancellationToken).ConfigureAwait(false)).Count == 0, "An empty store lists a version.");
		Require((await store.ListDevicesAsync(cancellationToken).ConfigureAwait(false)).Count == 0, "An empty store names a device.");

		_ = await AddVersionAsync(store, Entry(), cancellationToken).ConfigureAwait(false);

		Require(await store.GetAsync(harness.UnknownVersionId, cancellationToken).ConfigureAwait(false) is null, "An id that was never given out gives a version.");
		Require(await store.GetLatestAsync("cmdb-100", ConfigSource.Startup, cancellationToken).ConfigureAwait(false) is null, "A source without a version gives one.");
		Require(await store.GetLatestAsync("cmdb-200", ConfigSource.Running, cancellationToken).ConfigureAwait(false) is null, "A device without a version gives one.");
		Require((await ListAsync(store, Entry(key: "cmdb-200"), cancellationToken).ConfigureAwait(false)).Count == 0, "A device without a version has a list.");
	}

	private static async Task DeviceListAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		// Ordinal order puts the upper case key first, which an order by culture does not.
		foreach (ConfigArchiveEntry entry in (ConfigArchiveEntry[])[Entry(key: "cmdb-200"), Entry(), Entry() with { Source = ConfigSource.Startup }, Entry(key: "CMDB-300")])
		{
			_ = await AddVersionAsync(harness.Store, entry, cancellationToken).ConfigureAwait(false);
		}

		IReadOnlyList<string> devices = await harness.Store.ListDevicesAsync(cancellationToken).ConfigureAwait(false);

		Require(devices.SequenceEqual(["CMDB-300", "cmdb-100", "cmdb-200"], StringComparer.Ordinal), "The device list does not name every device once in ordinal order.");
	}
}
