// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// An in-memory <see cref="IFileTransferProvider"/>: the device is a dictionary of paths and bytes, and the provider only moves bytes, like the contract demands.
/// </summary>
internal sealed class FakeFileTransferProvider : IFileTransferProvider
{
	/// <summary>Gets the files of the fake device.</summary>
	internal Dictionary<string, byte[]> Device { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the permissions the last put was created with.</summary>
	internal UnixFileMode? LastCreateMode { get; private set; }

	/// <inheritdoc/>
	public string Protocol => "scp";

	/// <inheritdoc/>
	public async Task<FileTransferResult> TransferAsync(FileTransferDirection direction, string remotePath, Stream local, UnixFileMode? createMode = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(remotePath);
		ArgumentNullException.ThrowIfNull(local);
		cancellationToken.ThrowIfCancellationRequested();

		if (direction == FileTransferDirection.Put)
		{
			using MemoryStream copy = new();
			await local.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
			Device[remotePath] = copy.ToArray();
			LastCreateMode = createMode;
			return new FileTransferResult { BytesTransferred = copy.Length };
		}

		if (!Device.TryGetValue(remotePath, out byte[]? content))
		{
			throw new DeviceFileTransferException("The file was not found on the device.");
		}

		await local.WriteAsync(content, cancellationToken).ConfigureAwait(false);
		return new FileTransferResult { BytesTransferred = content.Length };
	}
}
