// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Volumes;

/// <inheritdoc cref="IMount" />
/// <summary>
/// Initializes a new instance of the <see cref="VolumeMount" /> struct.
/// </summary>
/// <param name="volume">The volume to mount on the host system.</param>
/// <param name="containerPath">The absolute path of a file or directory to mount in the container.</param>
/// <param name="accessMode">The Docker volume access mode.</param>
internal readonly struct VolumeMount(IVolume volume, string containerPath, AccessMode accessMode) : IMount
{
	// Do not set the volume name immediately in the constructor. This may raise an InvalidOperationException too early.
	// Depending on when the developer passes the instance to VolumeMount it may not exist yet.

	/// <inheritdoc />
	public MountType Type { get; } = MountType.Volume;

	/// <summary>
	/// Gets the mounted volume.
	/// </summary>
	/// <value>The volume.</value>
	internal IVolume Volume { get; } = volume;

	/// <inheritdoc />
	public AccessMode AccessMode { get; } = accessMode;

	/// <inheritdoc />
	public string Source => Volume.Name;

	/// <inheritdoc />
	public string Target { get; } = containerPath;

	/// <inheritdoc />
	public Task CreateAsync(CancellationToken ct = default) => Volume.CreateAsync(ct);

	/// <inheritdoc />
	public Task DeleteAsync(CancellationToken ct = default) => Volume.DeleteAsync(ct);
}
