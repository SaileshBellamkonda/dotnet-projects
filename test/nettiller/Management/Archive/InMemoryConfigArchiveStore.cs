// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The test double that the store contract runs against. It is a stub for now, so the contract tests fail.
/// </summary>
internal sealed class InMemoryConfigArchiveStore : IConfigArchiveStore
{
	/// <inheritdoc/>
	public Task<ConfigArchiveAddResult> AddAsync(ConfigArchiveEntry entry, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ConfigArchiveVersion?> GetLatestAsync(string deviceKey, ConfigSource source, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ConfigArchiveVersion?> GetAsync(string versionId, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<ConfigArchiveVersion>> ListAsync(string deviceKey, ConfigSource source, int max, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> ListDevicesAsync(CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
