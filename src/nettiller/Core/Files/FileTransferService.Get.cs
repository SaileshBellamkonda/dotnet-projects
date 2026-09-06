// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <content>The download.</content>
internal static partial class FileTransferService
{
	private static async Task<TransferOutcome> GetAsync(
		DeviceSession session,
		IFileTransferProvider provider,
		FileTransferPlan plan,
		RemoteFile remote,
		FileTransferEnvironment environment,
		CancellationToken cancellationToken)
	{
		FileTransferRequest request = plan.Request;
		FileTransferCommandSet commandSet = plan.CommandSet;
		LocalFileTarget target = plan.LocalTarget!.Value;
		bool includeMd5 = request.VerifyHash && commandSet.HashAlgorithm == FileHashAlgorithm.Md5;

		if (!await commandSet.FileExistsAsync(session, remote.FullPath, cancellationToken).ConfigureAwait(false))
		{
			throw new DeviceFileTransferException("The file was not found on the device.");
		}

		long size = await commandSet.GetFileSizeAsync(session, remote.FullPath, cancellationToken).ConfigureAwait(false);
		string? remoteHash = request.VerifyHash
			? await commandSet.GetRemoteHashAsync(session, remote.FullPath, cancellationToken).ConfigureAwait(false)
			: null;

		bool? existingMatches = null;
		ContentDigests? existing = null;
		if (TransferPlanner.NeedsExistingHashComparison(target.Exists, request.VerifyHash))
		{
			existing = await HashLocalFileAsync(target.FullPath, includeMd5, cancellationToken).ConfigureAwait(false);
			existingMatches = CompareHash(existing.For(commandSet.HashAlgorithm), remoteHash);
		}

		switch (TransferPlanner.Decide(target.Exists, request.Overwrite, request.VerifyHash, existingMatches))
		{
			case TransferDecision.SkipVerified:
				return new TransferOutcome(0, existing!, Verified: true, Skipped: true);
			case TransferDecision.RefuseExisting:
				throw new DeviceFileTransferException("A file is present at the local destination, and the request does not allow replacing it.");
		}

		string directory = Path.GetDirectoryName(target.FullPath)!;
		long? free = environment.LocalFreeSpace(directory);
		if (free is not null && !IsSpaceSufficient(free.Value, size))
		{
			throw new DeviceFileTransferException("There is not enough free space for the file in the local destination.");
		}

		string temporary = Path.Combine(directory, $".nettiller-{Guid.NewGuid():N}.part");
		try
		{
			ContentDigests received = await DownloadToFileAsync(provider, remote.FullPath, temporary, size, includeMd5, environment, cancellationToken).ConfigureAwait(false);

			bool verified = false;
			if (request.VerifyHash)
			{
				if (!CompareHash(received.For(commandSet.HashAlgorithm), remoteHash))
				{
					throw new DeviceFileTransferException("The hash of the downloaded file does not match the file on the device.");
				}

				verified = true;
			}

			MoveIntoPlace(temporary, target);
			return new TransferOutcome(received.Length, received, verified, Skipped: false);
		}
		catch
		{
			DeleteQuietly(temporary);
			throw;
		}
	}

	private static async Task<ContentDigests> HashLocalFileAsync(string fullPath, bool includeMd5, CancellationToken cancellationToken)
	{
		try
		{
			FileStream file = new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, FILE_BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan);
			await using (file.ConfigureAwait(false))
			{
				return await ContentHasher.ComputeAsync(file, includeMd5, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// The message of the framework names the path.
			throw new DeviceFileTransferException("The local file could not be read.");
		}
	}

	private static async Task<ContentDigests> DownloadToFileAsync(IFileTransferProvider provider, string remotePath, string temporaryPath, long size, bool includeMd5, FileTransferEnvironment environment, CancellationToken cancellationToken)
	{
		FileStreamOptions fileOptions = new()
		{
			Mode = FileMode.CreateNew,
			Access = FileAccess.Write,
			Share = FileShare.None,
			BufferSize = FILE_BUFFER_SIZE,
			Options = FileOptions.Asynchronous,
		};

		// A device file can hold anything (configuration, keys, images): owner-only from the moment it exists, like the session log. The moved file is this
		// file (rename), so an overwritten destination does not keep a wider mode of the file it replaces. Windows uses the ACL of the directory.
		if (!OperatingSystem.IsWindows())
		{
			fileOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		}

		FileStream file;
		try
		{
			file = new FileStream(temporaryPath, fileOptions);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// The message of the framework names the path.
			throw new DeviceFileTransferException("The local file could not be written.");
		}

		await using (file.ConfigureAwait(false))
		{
			DigestingWriteStream digesting = new(file, includeMd5, size);
			await using (digesting.ConfigureAwait(false))
			{
				// The provider returns when the file was received completely, so the digest is final.
				_ = await MoveBytesAsync(provider, FileTransferDirection.Get, remotePath, digesting, createMode: null, environment, cancellationToken).ConfigureAwait(false);
				await digesting.FlushAsync(cancellationToken).ConfigureAwait(false);
				return digesting.Complete();
			}
		}
	}

	private static void MoveIntoPlace(string temporary, LocalFileTarget target)
	{
		try
		{
			// A destination that did not exist must still not exist: Move without overwrite fails if another process created it meanwhile.
			File.Move(temporary, target.FullPath, overwrite: target.Exists);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// The message of the framework names the path.
			throw new DeviceFileTransferException("The downloaded file could not be moved into place.");
		}
	}

	private static void DeleteQuietly(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// The partial file is inside the transfer root and named with a random suffix; leaving it behind is harmless.
			_ = ex;
		}
	}
}
