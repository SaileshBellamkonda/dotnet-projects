// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Volumes;

/// <inheritdoc cref="IMount" />
/// <summary>
/// Initializes a new instance of the <see cref="TmpfsMount" /> struct.
/// </summary>
/// <param name="containerPath">The absolute path to mount the tmpfs in the container.</param>
/// <param name="accessMode">The Docker volume access mode.</param>
internal readonly struct TmpfsMount(string containerPath, AccessMode accessMode) : IMount
{
	/// <inheritdoc />
	public MountType Type { get; } = MountType.Tmpfs;

	/// <inheritdoc />
	public AccessMode AccessMode { get; } = accessMode;

	/// <inheritdoc />
	public string Source { get; } = string.Empty;

	/// <inheritdoc />
	public string Target { get; } = containerPath;

	/// <inheritdoc />
	public Task CreateAsync(CancellationToken ct = default) => Task.CompletedTask;

	/// <inheritdoc />
	public Task DeleteAsync(CancellationToken ct = default) => Task.CompletedTask;
}
