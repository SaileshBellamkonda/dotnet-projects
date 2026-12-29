// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Keeps the versions of device configurations.
/// </summary>
/// <remarks>
/// <para>
/// <b>Histories and order.</b> There is one history per device key and configuration source. Device keys are compared ordinally, so keys that differ in case
/// name different devices. The versions of a history are ordered by when they were added, not by <see cref="ConfigArchiveEntry.CapturedAt"/>: the latest
/// version is the last one added. A list that a method returns is a snapshot, which a later add does not change.
/// </para>
/// <para>
/// <b>Idempotence.</b> Adding an entry whose hash and text equal those of the latest version of its history stores nothing and returns that version,
/// whatever the other members say. Only the latest version decides, so a configuration that returns to an earlier state is a new version. Callers that add
/// one content at the same time make one version of it, so an add can be repeated after a failure.
/// </para>
/// <para>
/// <b>What is stored.</b> A store keeps the entry as it is given. It neither redacts nor normalizes, which the caller has done.
/// </para>
/// <para>
/// <b>Failures.</b> A store refuses a text longer than <see cref="ConfigArchiveOptions.MaxTextChars"/> and a blank device key with an
/// <see cref="ArgumentException"/>, and stores nothing. A store may also refuse, in the same way, a string that holds U+0000, which not every storage keeps. The message of every exception that a store throws is fixed text: it quotes no configuration text,
/// device key, device name, path or output of the storage, because the text of an exception reaches logs. A call whose token is cancelled ends with an
/// <see cref="OperationCanceledException"/>.
/// </para>
/// <para>
/// <see cref="ConfigArchiveStoreContractScenarios"/> checks these clauses against an implementation.
/// </para>
/// </remarks>
public interface IConfigArchiveStore
{
	/// <summary>Adds an entry as the newest version of its history, unless it equals the latest one in hash and text.</summary>
	/// <param name="entry">The entry to add.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what the store did and the id of the version that holds the content.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="entry"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the device key is blank or the text is longer than the cap.</exception>
	Task<ConfigArchiveAddResult> AddAsync(ConfigArchiveEntry entry, CancellationToken cancellationToken = default);

	/// <summary>Gets the newest version of a history.</summary>
	/// <param name="deviceKey">The device key.</param>
	/// <param name="source">The configuration source.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the version, or <see langword="null"/> when the history is empty.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="deviceKey"/> is blank.</exception>
	Task<ConfigArchiveVersion?> GetLatestAsync(string deviceKey, ConfigSource source, CancellationToken cancellationToken = default);

	/// <summary>Gets a version by its id.</summary>
	/// <param name="versionId">An id that the store returned.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the version, or <see langword="null"/> when no version has the id.</returns>
	/// <remarks>The form of an id belongs to the store, which may refuse a text of another form with an <see cref="ArgumentException"/>.</remarks>
	Task<ConfigArchiveVersion?> GetAsync(string versionId, CancellationToken cancellationToken = default);

	/// <summary>Lists the versions of a history, the last added first.</summary>
	/// <param name="deviceKey">The device key.</param>
	/// <param name="source">The configuration source.</param>
	/// <param name="max">The largest number of versions to return.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the versions; none when the history is empty.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="deviceKey"/> is blank.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="max"/> is less than one.</exception>
	Task<IReadOnlyList<ConfigArchiveVersion>> ListAsync(string deviceKey, ConfigSource source, int max, CancellationToken cancellationToken = default);

	/// <summary>Lists the device keys that have a version of any source.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns each device key once, in ordinal order.</returns>
	Task<IReadOnlyList<string>> ListDevicesAsync(CancellationToken cancellationToken = default);
}
