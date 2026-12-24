// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The test double that the store contract runs against: a store in memory. With a <see cref="ConfigArchiveStoreFault"/> it breaks one clause of the contract.
/// </summary>
/// <param name="maxTextChars">The largest text that the store takes.</param>
/// <param name="fault">What the store does wrong.</param>
internal sealed class InMemoryConfigArchiveStore(int maxTextChars, ConfigArchiveStoreFault fault = ConfigArchiveStoreFault.None) : IConfigArchiveStore
{
	private readonly Lock _gate = new();

	// In the order of adding, over every device and source.
	private readonly List<ConfigArchiveVersion> _versions = [];

	private StringComparer Keys => fault == ConfigArchiveStoreFault.FoldsTheKeyCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

	/// <inheritdoc/>
	public Task<ConfigArchiveAddResult> AddAsync(ConfigArchiveEntry entry, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(entry);
		Observe(cancellationToken);
		CheckKey(entry.DeviceKey);
		CheckLength(entry);

		entry = fault switch
		{
			ConfigArchiveStoreFault.ChangesTheText => entry with { Text = entry.Text + "\n" },
			ConfigArchiveStoreFault.NormalizesLineEnds => entry with { Text = entry.Text.ReplaceLineEndings("\n") },
			_ => entry,
		};

		lock (_gate)
		{
			ConfigArchiveVersion? same = FindSame(History(entry.DeviceKey, entry.Source), entry);
			if (same is not null)
			{
				return Task.FromResult(new ConfigArchiveAddResult { Status = ConfigArchiveAddStatus.Unchanged, VersionId = same.VersionId });
			}

			ConfigArchiveVersion version = new() { VersionId = (_versions.Count + 1).ToString(CultureInfo.InvariantCulture), Entry = entry };
			_versions.Add(version);
			return Task.FromResult(new ConfigArchiveAddResult { Status = ConfigArchiveAddStatus.Added, VersionId = version.VersionId });
		}
	}

	/// <inheritdoc/>
	public Task<ConfigArchiveVersion?> GetLatestAsync(string deviceKey, ConfigSource source, CancellationToken cancellationToken = default)
	{
		Observe(cancellationToken);
		CheckKey(deviceKey);
		lock (_gate)
		{
			return Task.FromResult(History(deviceKey, source).LastOrDefault());
		}
	}

	/// <inheritdoc/>
	public Task<ConfigArchiveVersion?> GetAsync(string versionId, CancellationToken cancellationToken = default)
	{
		Observe(cancellationToken);
		lock (_gate)
		{
			ConfigArchiveVersion? version = _versions.Find(version => string.Equals(version.VersionId, versionId, StringComparison.Ordinal));
			return Task.FromResult(version ?? (fault == ConfigArchiveStoreFault.AnswersAnyVersionId ? _versions.LastOrDefault() : null));
		}
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<ConfigArchiveVersion>> ListAsync(string deviceKey, ConfigSource source, int max, CancellationToken cancellationToken = default)
	{
		Observe(cancellationToken);
		CheckKey(deviceKey);
		if (fault != ConfigArchiveStoreFault.AcceptsBadArguments)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);
		}

		if (fault == ConfigArchiveStoreFault.GivesALiveList)
		{
			return Task.FromResult<IReadOnlyList<ConfigArchiveVersion>>(new LiveList(() => Newest(deviceKey, source, max)));
		}

		return Task.FromResult<IReadOnlyList<ConfigArchiveVersion>>(Newest(deviceKey, source, max));
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> ListDevicesAsync(CancellationToken cancellationToken = default)
	{
		Observe(cancellationToken);
		lock (_gate)
		{
			IEnumerable<string> keys = fault == ConfigArchiveStoreFault.NamesADevicePerSource
				? _versions.Select(static version => (version.Entry.DeviceKey, version.Entry.Source)).Distinct().Select(static history => history.DeviceKey)
				: _versions.Select(static version => version.Entry.DeviceKey).Distinct(Keys);

			return Task.FromResult<IReadOnlyList<string>>([.. keys.Order(StringComparer.Ordinal)]);
		}
	}

	private void Observe(CancellationToken cancellationToken)
	{
		if (fault != ConfigArchiveStoreFault.IgnoresCancellation)
		{
			cancellationToken.ThrowIfCancellationRequested();
		}
	}

	private void CheckKey(string deviceKey)
	{
		if (fault != ConfigArchiveStoreFault.AcceptsBadArguments)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(deviceKey);
		}
	}

	private void CheckLength(ConfigArchiveEntry entry)
	{
		if (fault == ConfigArchiveStoreFault.IgnoresTheCap || entry.Text.Length <= maxTextChars)
		{
			return;
		}

		string message = fault == ConfigArchiveStoreFault.QuotesTheTextWhenItRefuses
			? "The configuration text is too long: " + entry.Text
			: "The configuration text is longer than the archive allows.";
		throw new ArgumentException(message, nameof(entry));
	}

	private IEnumerable<ConfigArchiveVersion> History(string deviceKey, ConfigSource source) =>
		_versions.Where(version => Keys.Equals(version.Entry.DeviceKey, deviceKey) && version.Entry.Source == source);

	private ConfigArchiveVersion? FindSame(IEnumerable<ConfigArchiveVersion> history, ConfigArchiveEntry entry)
	{
		bool Same(ConfigArchiveVersion version) =>
			string.Equals(version.Entry.Sha256, entry.Sha256, StringComparison.Ordinal)
			&& (fault == ConfigArchiveStoreFault.ComparesTheHashOnly || string.Equals(version.Entry.Text, entry.Text, StringComparison.Ordinal));

		return fault switch
		{
			ConfigArchiveStoreFault.AlwaysAdds => null,
			ConfigArchiveStoreFault.ComparesEveryVersion => history.LastOrDefault(Same),
			_ => history.LastOrDefault() is { } latest && Same(latest) ? latest : null,
		};
	}

	private ConfigArchiveVersion[] Newest(string deviceKey, ConfigSource source, int max)
	{
		lock (_gate)
		{
			IEnumerable<ConfigArchiveVersion> history = History(deviceKey, source);
			IEnumerable<ConfigArchiveVersion> ordered = fault switch
			{
				ConfigArchiveStoreFault.ListsTheOldestFirst => history,
				ConfigArchiveStoreFault.OrdersByCaptureTime => history.OrderByDescending(static version => version.Entry.CapturedAt),
				_ => history.Reverse(),
			};

			return [.. ordered.Take(max)];
		}
	}

	private sealed class LiveList(Func<ConfigArchiveVersion[]> read) : IReadOnlyList<ConfigArchiveVersion>
	{
		public int Count => read().Length;

		public ConfigArchiveVersion this[int index] => read()[index];

		public IEnumerator<ConfigArchiveVersion> GetEnumerator() => ((IEnumerable<ConfigArchiveVersion>)read()).GetEnumerator();

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}
}
