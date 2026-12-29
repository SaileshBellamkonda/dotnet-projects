// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

// The lookup by name, and the entries and assertions that the scenarios share. No message quotes what a store gave back.
public static partial class ConfigArchiveStoreContractScenarios
{
	private const string HASH_ONE = "1111111111111111111111111111111111111111111111111111111111111111";

	private const string HASH_TWO = "2222222222222222222222222222222222222222222222222222222222222222";

	// Whole seconds, which every kind of store keeps exactly.
	private static readonly DateTimeOffset _capturedAt = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank, or there is no scenario of that name.</exception>
	public static ConfigArchiveStoreContractScenario Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return All.FirstOrDefault(scenario => string.Equals(scenario.Name, name, StringComparison.Ordinal))
			?? throw new ArgumentException($"There is no archive store contract scenario named '{name}'.", nameof(name));
	}

	private static ConfigArchiveEntry Entry(string text = "hostname edge-1", string hash = HASH_ONE, string key = "cmdb-100") => new()
	{
		DeviceKey = key,
		Name = "edge-1",
		Source = ConfigSource.Running,
		DeviceType = "cisco_ios",
		Text = text,
		Sha256 = hash,
		CapturedAt = _capturedAt,
	};

	private static void Require(bool condition, string message)
	{
		if (!condition)
		{
			throw new ConfigArchiveStoreContractViolationException(message);
		}
	}

	private static async Task<string> AddVersionAsync(IConfigArchiveStore store, ConfigArchiveEntry entry, CancellationToken cancellationToken)
	{
		ConfigArchiveAddResult result = await store.AddAsync(entry, cancellationToken).ConfigureAwait(false);
		Require(result.Status == ConfigArchiveAddStatus.Added, "A content that differs from the latest version of its history was not added.");
		return result.VersionId;
	}

	private static Task<IReadOnlyList<ConfigArchiveVersion>> ListAsync(IConfigArchiveStore store, ConfigArchiveEntry history, CancellationToken cancellationToken) =>
		store.ListAsync(history.DeviceKey, history.Source, 10, cancellationToken);

	private static void RequireVersion(ConfigArchiveVersion? version, string id, ConfigArchiveEntry entry, string subject)
	{
		Require(version is not null, $"There is no {subject}.");
		Require(string.Equals(version!.VersionId, id, StringComparison.Ordinal), $"The id of {subject} is not the expected one.");
		Require(version.Entry.Equals(entry), $"The entry of {subject} differs from the entry that was added.");
	}

	private static void RequireIds(IReadOnlyList<ConfigArchiveVersion> versions, string[] ids, string subject) =>
		Require(versions.Select(static version => version.VersionId).SequenceEqual(ids, StringComparer.Ordinal), $"The versions of {subject} are not the expected ones in the order of adding, the last one first.");

	private static async Task<TException> RequireThrowsAsync<TException>(Func<Task> call, string subject)
		where TException : Exception
	{
		try
		{
			await call().ConfigureAwait(false);
		}
		catch (TException expected)
		{
			return expected;
		}
		catch (Exception other)
		{
			throw new ConfigArchiveStoreContractViolationException($"The store threw {other.GetType().Name} on {subject}, not {typeof(TException).Name}.", other);
		}

		throw new ConfigArchiveStoreContractViolationException($"The store did not throw {typeof(TException).Name} on {subject}.");
	}
}
