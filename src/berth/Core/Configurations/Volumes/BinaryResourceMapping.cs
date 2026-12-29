// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Volumes;

/// <inheritdoc cref="IResourceMapping" />
/// <summary>
/// Initializes a new instance of the <see cref="BinaryResourceMapping" /> class.
/// </summary>
/// <param name="resourceContent">The byte array content to map in the container.</param>
/// <param name="containerPath">The absolute path of a file to map in the container.</param>
/// <param name="uid">The user ID to set for the copied resource.</param>
/// <param name="gid">The group ID to set for the copied resource.</param>
/// <param name="fileMode">The POSIX file mode permission.</param>
internal class BinaryResourceMapping(byte[] resourceContent,
	string containerPath,
	uint uid,
	uint gid,
	UnixFileModes fileMode) : FileResourceMapping(
		string.Empty,
		containerPath,
		uid,
		gid,
		fileMode)
{
	private readonly byte[] _resourceContent = resourceContent;

	/// <inheritdoc />
	public override Task<byte[]> GetAllBytesAsync(CancellationToken ct = default) => Task.FromResult(_resourceContent);
}
