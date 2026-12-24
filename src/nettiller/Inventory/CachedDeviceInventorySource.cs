// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// An inventory source that keeps the listing of another source for a while, so that the other source is not read on every call.
/// </summary>
/// <remarks>
/// <para>
/// A listing is served from memory until it is older than <see cref="InventoryCacheOptions.TimeToLive"/>. Callers that find it too old share one read of the inner source. When that read fails, the last listing is served
/// for up to <see cref="InventoryCacheOptions.MaxStale"/> longer and <see cref="IsStale"/> says so.
/// </para>
/// </remarks>
public sealed class CachedDeviceInventorySource : IDeviceInventorySource
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CachedDeviceInventorySource"/> class.
	/// </summary>
	/// <param name="inner">The source whose listing is kept. Its name becomes the name of this source.</param>
	/// <param name="options">The settings.</param>
	/// <param name="timeProvider">The clock that the age of a listing is measured with, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="inner"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	public CachedDeviceInventorySource(IDeviceInventorySource inner, InventoryCacheOptions options, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(inner);
		ArgumentNullException.ThrowIfNull(options);

		Name = inner.Name;
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <summary>Gets when the listing that is served was read from the inner source.</summary>
	/// <value>The time of the last read that succeeded, or <see langword="null"/> before the first one.</value>
	public DateTimeOffset? LastRefreshedAt { get; }

	/// <summary>Gets whether the listing that is served is older than its time to live because a refresh failed.</summary>
	/// <value><see langword="true"/> while a stale listing is served.</value>
	public bool IsStale { get; }

	/// <inheritdoc/>
	public IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <summary>Reads the inner source now, whatever the age of the kept listing.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the listing has been read.</returns>
	public Task RefreshAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
