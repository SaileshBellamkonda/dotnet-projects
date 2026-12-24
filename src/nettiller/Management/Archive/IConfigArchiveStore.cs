// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Keeps the versions of device configurations, one history per device key and configuration source.
/// </summary>
/// <remarks>
/// An implementation stores the entry as it is given. It neither redacts nor normalizes, which the caller has done.
/// </remarks>
public interface IConfigArchiveStore
{
	/// <summary>Adds an entry as the newest version of its device and source, unless it equals the latest one in hash and text.</summary>
	/// <param name="entry">The entry to add.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what the store did and the id of the version that holds the content.</returns>
	Task<ConfigArchiveAddResult> AddAsync(ConfigArchiveEntry entry, CancellationToken cancellationToken = default);

	/// <summary>Gets the newest version of a device and source.</summary>
	/// <param name="deviceKey">The device key.</param>
	/// <param name="source">The configuration source.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the version, or <see langword="null"/> when there is none.</returns>
	Task<ConfigArchiveVersion?> GetLatestAsync(string deviceKey, ConfigSource source, CancellationToken cancellationToken = default);

	/// <summary>Gets a version by its id.</summary>
	/// <param name="versionId">The id of the version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the version, or <see langword="null"/> when there is none.</returns>
	Task<ConfigArchiveVersion?> GetAsync(string versionId, CancellationToken cancellationToken = default);

	/// <summary>Lists the versions of a device and source, newest first.</summary>
	/// <param name="deviceKey">The device key.</param>
	/// <param name="source">The configuration source.</param>
	/// <param name="max">The largest number of versions to return; positive.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the versions.</returns>
	Task<IReadOnlyList<ConfigArchiveVersion>> ListAsync(string deviceKey, ConfigSource source, int max, CancellationToken cancellationToken = default);

	/// <summary>Lists the device keys that have a version.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns each device key once.</returns>
	Task<IReadOnlyList<string>> ListDevicesAsync(CancellationToken cancellationToken = default);
}
