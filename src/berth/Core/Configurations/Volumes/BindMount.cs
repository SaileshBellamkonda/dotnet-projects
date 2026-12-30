// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Volumes;

/// <inheritdoc cref="IMount" />
/// <summary>
/// Initializes a new instance of the <see cref="BindMount" /> struct.
/// </summary>
/// <param name="hostPath">The absolute path of a file or directory to mount on the host system.</param>
/// <param name="containerPath">The absolute path of a file or directory to mount in the container.</param>
/// <param name="accessMode">The Docker volume access mode.</param>
internal readonly struct BindMount(string hostPath, string containerPath, AccessMode accessMode) : IMount
{
	public MountType Type { get; } = MountType.Bind;

	/// <inheritdoc />
	public string Source { get; } = hostPath;

	/// <inheritdoc />
	public string Target { get; } = containerPath;

	/// <inheritdoc />
	public AccessMode AccessMode { get; } = accessMode;

	/// <inheritdoc />
	public Task CreateAsync(CancellationToken ct = default) => Task.CompletedTask;

	/// <inheritdoc />
	public Task DeleteAsync(CancellationToken ct = default) => Task.CompletedTask;
}
