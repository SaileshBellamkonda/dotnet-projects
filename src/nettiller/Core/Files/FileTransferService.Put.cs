// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Files;

/// <content>The upload.</content>
internal static partial class FileTransferService
{
	private static async Task<TransferOutcome> PutAsync(
		DeviceSession session,
		IFileTransferProvider provider,
		FileTransferPlan plan,
		RemoteFile remote,
		FileTransferEnvironment environment,
		CancellationToken cancellationToken)
	{
		FileTransferRequest request = plan.Request;
		FileTransferCommandSet commandSet = plan.CommandSet;
		bool includeMd5 = request.VerifyHash && commandSet.HashAlgorithm == FileHashAlgorithm.Md5;

		// Opened before the first command of the upload, so that a source that cannot be read leaves the device alone.
		Stream source = OpenSource(plan);
		await using (source.ConfigureAwait(false))
		{
			long length = source.Length;
			bool exists = await commandSet.FileExistsAsync(session, remote.FullPath, cancellationToken).ConfigureAwait(false);

			ContentDigests? before = null;
			bool? existingMatches = null;
			if (TransferPlanner.NeedsExistingHashComparison(exists, request.VerifyHash))
			{
				before = await ContentHasher.ComputeAsync(source, includeMd5, cancellationToken).ConfigureAwait(false);
				source.Position = 0;
				string existing = await commandSet.GetRemoteHashAsync(session, remote.FullPath, cancellationToken).ConfigureAwait(false);
				existingMatches = CompareHash(before.For(commandSet.HashAlgorithm), existing);
			}

			switch (TransferPlanner.Decide(exists, request.Overwrite, request.VerifyHash, existingMatches))
			{
				case TransferDecision.SkipVerified:
					return new TransferOutcome(0, before!, Verified: true, Skipped: true);
				case TransferDecision.RefuseExisting:
					throw new DeviceFileTransferException("A file is present at the remote destination, and the request does not allow replacing it.");
			}

			long free = await commandSet.GetFreeSpaceAsync(session, remote.FileSystem, remote.FullPath, cancellationToken).ConfigureAwait(false);
			if (!IsSpaceSufficient(free, length))
			{
				throw new DeviceFileTransferException("The device does not have enough free space for the file.");
			}

			bool staged = commandSet.StagesUploads;
			string target = remote.FullPath;
			if (staged)
			{
				target = FileTransferPlan.ValidateFullPath(commandSet, remote.FileSystem, commandSet.GetStagingPath(plan.Path, environment.NewStagingToken()));
				await PrepareStagingAsync(session, commandSet, target, environment, cancellationToken).ConfigureAwait(false);
			}

			try
			{
				ContentDigests sent = await SendAsync(provider, target, source, includeMd5, staged ? STAGED_FILE_MODE : null, environment, cancellationToken).ConfigureAwait(false);
				if (sent.Length != length || source.Length != length || (before is not null && !string.Equals(sent.Sha256, before.Sha256, StringComparison.Ordinal)))
				{
					throw new DeviceFileTransferException("The local file changed while it was being sent.");
				}

				if (request.VerifyHash)
				{
					string written = await commandSet.GetRemoteHashAsync(session, target, cancellationToken).ConfigureAwait(false);
					if (!CompareHash(sent.For(commandSet.HashAlgorithm), written))
					{
						throw new DeviceFileTransferException("The hash of the file on the device does not match the source.");
					}
				}

				if (staged)
				{
					await CommitAsync(session, plan, target, remote.FullPath, environment, cancellationToken).ConfigureAwait(false);
				}

				return new TransferOutcome(sent.Length, sent, request.VerifyHash, Skipped: false);
			}
			catch (Exception ex)
			{
				// Only what this transfer created is removed: its staged file, or a destination that was not there before.
				if (staged || !exists)
				{
					await DeleteQuietlyOnDeviceAsync(session, commandSet, target, staged, environment).ConfigureAwait(false);
				}
				else if (ex is DeviceFileTransferException)
				{
					throw new DeviceFileTransferException("The upload failed after it started, and the file at the destination may be incomplete or replaced.", ex);
				}

				throw;
			}
		}
	}

	private static Stream OpenSource(FileTransferPlan plan)
	{
		if (plan.LocalSource is null)
		{
			ReadOnlyMemory<byte> content = plan.Request.Content!.Value;
			ArraySegment<byte> bytes = MemoryMarshal.TryGetArray(content, out ArraySegment<byte> segment) ? segment : new ArraySegment<byte>(content.ToArray());
			return new MemoryStream(bytes.Array!, bytes.Offset, bytes.Count, writable: false);
		}

		try
		{
			return new LocalSourceStream(plan.LocalSource);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// The message of the framework names the path.
			throw LocalReadFailure();
		}
	}

	private static DeviceFileTransferException LocalReadFailure() => new("The local file could not be read.");

	private static async Task<ContentDigests> SendAsync(
		IFileTransferProvider provider,
		string remotePath,
		Stream source,
		bool includeMd5,
		UnixFileMode? createMode,
		FileTransferEnvironment environment,
		CancellationToken cancellationToken)
	{
		DigestingReadStream digesting = new(source, includeMd5);
		await using (digesting.ConfigureAwait(false))
		{
			// The provider returns when the device has the whole file, so the digests are final.
			_ = await MoveBytesAsync(provider, FileTransferDirection.Put, remotePath, digesting, createMode, environment, cancellationToken).ConfigureAwait(false);
			return digesting.Complete();
		}
	}

	// A refusal to prepare means that nothing of this transfer is there, and what holds the name belongs to someone else. Any other failure leaves that open, so it is cleaned up.
	private static async Task PrepareStagingAsync(DeviceSession session, FileTransferCommandSet commandSet, string stagedPath, FileTransferEnvironment environment, CancellationToken cancellationToken)
	{
		try
		{
			using ChangingScope changing = ChangingDevice(session);
			await commandSet.PrepareStagingAsync(session, stagedPath, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not DeviceFileTransferException)
		{
			await DeleteQuietlyOnDeviceAsync(session, commandSet, stagedPath, staged: true, environment).ConfigureAwait(false);
			throw;
		}
	}

	private static async Task CommitAsync(DeviceSession session, FileTransferPlan plan, string stagedPath, string fullPath, FileTransferEnvironment environment, CancellationToken cancellationToken)
	{
		using ChangingScope changing = ChangingDevice(session);
		StagedFilePermissions permissions = await plan.CommandSet.CommitStagedFileAsync(session, stagedPath, fullPath, cancellationToken).ConfigureAwait(false);
		if (permissions is StagedFilePermissions.Unknown or StagedFilePermissions.Restricted or StagedFilePermissions.Failed)
		{
			FileTransferLog.PermissionsNotCopied(environment.Logger ?? NullLogger.Instance, plan.DeviceType, permissions);
		}
	}

	/// <summary>The local file of an upload. A read that fails while the file is sent is reported like a file that cannot be opened, without the path the message of the framework names.</summary>
	private sealed class LocalSourceStream(string path) : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, FILE_BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan)
	{
		public override int Read(Span<byte> buffer)
		{
			try
			{
				return base.Read(buffer);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				throw LocalReadFailure();
			}
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			try
			{
				return await base.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				throw LocalReadFailure();
			}
		}
	}
}
