// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// A file transfer provider whose device is a dictionary: it moves bytes between the stream of the caller and a path, the way the contract demands, and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// An upload reads the stream in blocks (so a digesting stream sees the content the way it does on a real channel) and hands the file to <see cref="OnUploaded"/>, which a fake device uses to put it in
/// its file table. A download writes <see cref="Remote"/> to the stream in blocks. The hooks make the failures of a real channel reproducible: <see cref="BeforeTransfer"/> blocks or cancels,
/// <see cref="Failure"/> fails the call, <see cref="FailAfterBytes"/> fails it midway.
/// </para>
/// <para>
/// The provider takes the start limit of the transfer service like the SCP codec does (<see cref="IStartBoundedFileTransferProvider"/>) and records it in <see cref="StartTimeouts"/>; it has no use for it, since
/// a scripted device always answers.
/// </para>
/// </remarks>
internal sealed class ScriptedFileTransferProvider : IStartBoundedFileTransferProvider
{
	private const int BLOCK_SIZE = 8192;

	/// <inheritdoc/>
	public string Protocol => "scp";

	/// <summary>Gets the calls the provider got, in order.</summary>
	public List<(FileTransferDirection Direction, string RemotePath, UnixFileMode? CreateMode)> Calls { get; } = [];

	/// <summary>Gets the start limits the provider was given, one per transfer, in order.</summary>
	public List<TimeSpan> StartTimeouts { get; } = [];

	/// <summary>Gets the uploads that completed, in order: the path and the content.</summary>
	public List<(string RemotePath, byte[] Content)> Uploads { get; } = [];

	/// <summary>Gets the paths of the downloads, in order.</summary>
	public IEnumerable<string> Downloads => Calls.Where(static call => call.Direction == FileTransferDirection.Get).Select(static call => call.RemotePath);

	/// <summary>Gets the files a download serves, by the path the provider is asked for.</summary>
	public Dictionary<string, byte[]> Remote { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets or sets what is done with an uploaded file: the path and the bytes.</summary>
	public Action<string, byte[]>? OnUploaded { get; set; }

	/// <summary>Gets or sets what runs when a transfer starts, before any byte moves; it can wait on the token or cancel.</summary>
	public Func<CancellationToken, Task>? BeforeTransfer { get; set; }

	/// <summary>Gets or sets an action run during an upload with the first half of the content, as a device that received part of the file would hold it.</summary>
	public Action<string, byte[]>? OnPartialUpload { get; set; }

	/// <summary>Gets or sets a function run right after <see cref="OnPartialUpload"/>: the moment a connection drops, a token is cancelled, or the time limit passes mid-copy. The upload continues when it returns.</summary>
	public Func<CancellationToken, Task>? AfterPartialUpload { get; set; }

	/// <summary>Gets or sets the exception every call throws, after <see cref="BeforeTransfer"/>.</summary>
	public Exception? Failure { get; set; }

	/// <summary>Gets or sets the number of bytes after which a transfer fails with <see cref="DeviceFileTransferException"/>, or <see langword="null"/> for none.</summary>
	public long? FailAfterBytes { get; set; }

	/// <summary>Gets or sets how many more bytes than the file holds a download writes, to play a device that sends more than it announced.</summary>
	public int ExtraBytes { get; set; }

	/// <inheritdoc/>
	public Task<FileTransferResult> TransferAsync(FileTransferDirection direction, string remotePath, Stream local, UnixFileMode? createMode, TimeSpan startTimeout, CancellationToken cancellationToken)
	{
		StartTimeouts.Add(startTimeout);
		return TransferAsync(direction, remotePath, local, createMode, cancellationToken);
	}

	/// <inheritdoc/>
	public async Task<FileTransferResult> TransferAsync(FileTransferDirection direction, string remotePath, Stream local, UnixFileMode? createMode = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(remotePath);
		ArgumentNullException.ThrowIfNull(local);

		Calls.Add((direction, remotePath, createMode));
		if (BeforeTransfer is not null)
		{
			await BeforeTransfer(cancellationToken);
		}

		cancellationToken.ThrowIfCancellationRequested();
		if (Failure is not null)
		{
			throw Failure;
		}

		return direction == FileTransferDirection.Put
			? await UploadAsync(remotePath, local, cancellationToken)
			: await DownloadAsync(remotePath, local, cancellationToken);
	}

	private async Task<FileTransferResult> UploadAsync(string remotePath, Stream local, CancellationToken cancellationToken)
	{
		using MemoryStream received = new();
		byte[] block = new byte[BLOCK_SIZE];
		int read;
		while ((read = await local.ReadAsync(block, cancellationToken)) > 0)
		{
			await received.WriteAsync(block.AsMemory(0, read), cancellationToken);
			if (FailAfterBytes is { } limit && received.Length >= limit)
			{
				throw new DeviceFileTransferException("The SCP upload failed.");
			}
		}

		byte[] content = received.ToArray();
		if (AfterPartialUpload is not null)
		{
			OnPartialUpload?.Invoke(remotePath, content[..(content.Length / 2)]);
			await AfterPartialUpload(cancellationToken);
		}

		Uploads.Add((remotePath, content));
		OnUploaded?.Invoke(remotePath, content);
		return new FileTransferResult { BytesTransferred = received.Length };
	}

	private async Task<FileTransferResult> DownloadAsync(string remotePath, Stream local, CancellationToken cancellationToken)
	{
		if (!Remote.TryGetValue(remotePath, out byte[]? content))
		{
			throw new DeviceFileTransferException("The SCP download failed.");
		}

		long sent = 0;
		for (int offset = 0; offset < content.Length; offset += BLOCK_SIZE)
		{
			int count = Math.Min(BLOCK_SIZE, content.Length - offset);
			await local.WriteAsync(content.AsMemory(offset, count), cancellationToken);
			sent += count;
			if (FailAfterBytes is { } limit && sent >= limit)
			{
				throw new DeviceFileTransferException("The SCP download failed.");
			}
		}

		if (ExtraBytes > 0)
		{
			await local.WriteAsync(new byte[ExtraBytes], cancellationToken);
			sent += ExtraBytes;
		}

		return new FileTransferResult { BytesTransferred = sent };
	}
}
