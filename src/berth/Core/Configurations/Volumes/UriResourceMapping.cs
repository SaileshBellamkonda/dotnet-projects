// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Volumes;

/// <inheritdoc cref="IResourceMapping" />
/// <summary>
/// Initializes a new instance of the <see cref="UriResourceMapping" /> class.
/// </summary>
/// <param name="uri">The URL of the file to download.</param>
/// <param name="containerPath">The absolute path of the file to map in the container.</param>
/// <param name="uid">The user ID to set for the copied resource.</param>
/// <param name="gid">The group ID to set for the copied resource.</param>
/// <param name="fileMode">The POSIX file mode permission.</param>
internal sealed class UriResourceMapping(Uri uri,
	string containerPath,
	uint uid,
	uint gid,
	UnixFileModes fileMode) : IResourceMapping
{
	private readonly Uri _uri = uri;

	/// <inheritdoc />
	public MountType Type { get; } = MountType.Bind;

	/// <inheritdoc />
	public AccessMode AccessMode { get; } = AccessMode.ReadOnly;

	/// <inheritdoc />
	public string Source { get; } = uri.AbsoluteUri;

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
	public async Task<byte[]> GetAllBytesAsync(CancellationToken ct = default)
	{
		using var httpClient = new HttpClient();
		return await httpClient.GetByteArrayAsync(_uri, ct)
			.ConfigureAwait(false);
	}
}
