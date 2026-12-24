// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// A store for the capture tests: it records what it is given and answers every add as a new version. It is no archive; it holds no history to read.
/// </summary>
internal sealed class RecordingConfigArchiveStore : IConfigArchiveStore
{
	/// <summary>Gets the entries that were added, in order.</summary>
	public List<ConfigArchiveEntry> Added { get; } = [];

	/// <inheritdoc/>
	public Task<ConfigArchiveAddResult> AddAsync(ConfigArchiveEntry entry, CancellationToken cancellationToken = default)
	{
		Added.Add(entry);
		return Task.FromResult(new ConfigArchiveAddResult
		{
			Status = ConfigArchiveAddStatus.Added,
			VersionId = Added.Count.ToString(CultureInfo.InvariantCulture),
		});
	}

	/// <inheritdoc/>
	public Task<ConfigArchiveVersion?> GetLatestAsync(string deviceKey, ConfigSource source, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ConfigArchiveVersion?> GetAsync(string versionId, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<ConfigArchiveVersion>> ListAsync(string deviceKey, ConfigSource source, int max, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> ListDevicesAsync(CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();
}
