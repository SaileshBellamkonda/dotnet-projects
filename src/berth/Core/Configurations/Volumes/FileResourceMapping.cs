// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Volumes;

/// <inheritdoc cref="IResourceMapping" />
/// <summary>
/// Initializes a new instance of the <see cref="FileResourceMapping" /> class.
/// </summary>
/// <param name="hostPath">The absolute path of a file to map on the host system.</param>
/// <param name="containerPath">The absolute path of a file to map in the container.</param>
/// <param name="uid">The user ID to set for the copied resource.</param>
/// <param name="gid">The group ID to set for the copied resource.</param>
/// <param name="fileMode">The POSIX file mode permission.</param>
internal class FileResourceMapping(
	string hostPath,
	string containerPath,
	uint uid,
	uint gid,
	UnixFileModes fileMode) : IResourceMapping
{
	/// <inheritdoc />
	public MountType Type { get; } = MountType.Bind;

	/// <inheritdoc />
	public AccessMode AccessMode { get; } = AccessMode.ReadOnly;

	/// <inheritdoc />
	public string Source { get; } = hostPath;

	/// <inheritdoc />
	public string Target { get; } = containerPath;

	/// <inheritdoc />
	public uint UserId { get; } = uid;

	/// <inheritdoc />
	public uint GroupId { get; } = gid;

	/// <inheritdoc />
	public UnixFileModes FileMode { get; } = fileMode;

	/// <inheritdoc />
	public Task CreateAsync(CancellationToken ct = default) => Task.CompletedTask;

	/// <inheritdoc />
	public Task DeleteAsync(CancellationToken ct = default) => Task.CompletedTask;

	/// <inheritdoc />
	public virtual Task<byte[]> GetAllBytesAsync(CancellationToken ct = default) => File.ReadAllBytesAsync(Source, ct);
}
