// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

// The scenarios of what a store refuses, and of callers that cancel or come together.
public static partial class ConfigArchiveStoreContractScenarios
{
	private const int CALLERS = 8;

	private const int SMALLEST_CAP = 256;

	private static async Task CapAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		IConfigArchiveStore store = harness.Store;
		int cap = harness.MaxTextChars;
		Require(cap >= SMALLEST_CAP, "The harness gives a cap below 256 characters.");
		ConfigArchiveEntry largest = Entry(new string('a', cap));
		string id = await AddVersionAsync(store, largest, cancellationToken).ConfigureAwait(false);
		const string SECRET_LINE = "snmp-server community Over-Cap-1 ";
		ConfigArchiveEntry tooLong = Entry(SECRET_LINE + new string('b', cap + 1 - SECRET_LINE.Length), HASH_TWO);

		ArgumentException refusal = await RequireThrowsAsync<ArgumentException>(() => store.AddAsync(tooLong, cancellationToken), "adding a text longer than the cap").ConfigureAwait(false);

		for (Exception? current = refusal; current is not null; current = current.InnerException)
		{
			foreach (string text in (string[])["Over-Cap-1", tooLong.DeviceKey, tooLong.Name!])
			{
				Require(!current.Message.Contains(text, StringComparison.OrdinalIgnoreCase), "The message of the refusal holds configuration text, the device key or the device name.");
			}
		}

		RequireVersion(await store.GetLatestAsync(largest.DeviceKey, largest.Source, cancellationToken).ConfigureAwait(false), id, largest, "the latest version after a refusal");
		Require((await ListAsync(store, largest, cancellationToken).ConfigureAwait(false)).Count == 1, "A refused entry is listed.");
	}

	private static async Task BadArgumentsAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		IConfigArchiveStore store = harness.Store;
		foreach (string blank in (string[])[string.Empty, "   "])
		{
			_ = await RequireThrowsAsync<ArgumentException>(() => store.AddAsync(Entry(key: blank), cancellationToken), "adding an entry with a blank device key").ConfigureAwait(false);
			_ = await RequireThrowsAsync<ArgumentException>(() => store.GetLatestAsync(blank, ConfigSource.Running, cancellationToken), "reading the latest version of a blank device key").ConfigureAwait(false);
			_ = await RequireThrowsAsync<ArgumentException>(() => store.ListAsync(blank, ConfigSource.Running, 1, cancellationToken), "listing a blank device key").ConfigureAwait(false);
		}

		foreach (int max in (int[])[0, -1])
		{
			_ = await RequireThrowsAsync<ArgumentOutOfRangeException>(() => store.ListAsync("cmdb-100", ConfigSource.Running, max, cancellationToken), "listing fewer than one version").ConfigureAwait(false);
		}

		Require((await store.ListDevicesAsync(cancellationToken).ConfigureAwait(false)).Count == 0, "A refused entry is stored.");
	}

	private static async Task CancelledAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		IConfigArchiveStore store = harness.Store;
		CancellationToken cancelled = new(canceled: true);

		_ = await RequireThrowsAsync<OperationCanceledException>(() => store.AddAsync(Entry(), cancelled), "adding with a cancelled token").ConfigureAwait(false);

		Require((await store.ListDevicesAsync(cancellationToken).ConfigureAwait(false)).Count == 0, "A cancelled add stored a version.");
		string id = await AddVersionAsync(store, Entry(), cancellationToken).ConfigureAwait(false);
		_ = await RequireThrowsAsync<OperationCanceledException>(() => store.GetLatestAsync("cmdb-100", ConfigSource.Running, cancelled), "reading the latest version with a cancelled token").ConfigureAwait(false);
		_ = await RequireThrowsAsync<OperationCanceledException>(() => store.GetAsync(id, cancelled), "reading a version with a cancelled token").ConfigureAwait(false);
		_ = await RequireThrowsAsync<OperationCanceledException>(() => store.ListAsync("cmdb-100", ConfigSource.Running, 1, cancelled), "listing versions with a cancelled token").ConfigureAwait(false);
		_ = await RequireThrowsAsync<OperationCanceledException>(() => store.ListDevicesAsync(cancelled), "listing devices with a cancelled token").ConfigureAwait(false);
	}

	private static async Task ConcurrentAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		IConfigArchiveStore store = harness.Store;
		TaskCompletionSource start = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<ConfigArchiveAddResult>[] adds =
		[
			.. Enumerable.Range(0, CALLERS).Select(_ => Task.Run(
				async () =>
				{
					await start.Task.ConfigureAwait(false);
					return await store.AddAsync(Entry(), cancellationToken).ConfigureAwait(false);
				},
				cancellationToken)),
		];
		start.SetResult();

		ConfigArchiveAddResult[] results = await Task.WhenAll(adds).WaitAsync(cancellationToken).ConfigureAwait(false);

		Require(results.Count(static result => result.Status == ConfigArchiveAddStatus.Added) == 1, "Callers that added one content together did not add exactly one version.");
		Require(results.Select(static result => result.VersionId).Distinct(StringComparer.Ordinal).Count() == 1, "Callers that added one content together were not all given the id of the one version.");
		Require((await ListAsync(store, Entry(), cancellationToken).ConfigureAwait(false)).Count == 1, "Callers that added one content together left more than one version.");
	}
}
