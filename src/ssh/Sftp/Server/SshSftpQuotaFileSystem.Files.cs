// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

internal sealed partial class SshSftpQuotaFileSystem
{
	/// <summary>An open file whose growth is counted.</summary>
	/// <remarks>
	/// <para>
	/// Specification: draft-ietf-secsh-filexfer-02 sections 6.3 and 6.4; draft-ietf-secsh-filexfer-13 section 8.1.1
	/// (delete on close).
	/// </para>
	/// </remarks>
	private sealed class CountedFile(SshSftpQuotaFileSystem files, ISshSftpFile file, string path, SshSftpOpenOptions options) : ISshSftpFile
	{
		public ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			file.ReadAsync(offset, buffer, cancellationToken);

		public async ValueTask WriteAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
		{
			using IDisposable held = await files.Quota.HoldNamesAsync(cancellationToken, path).ConfigureAwait(false);
			SshSftpAttributes before = await file.GetAttributesAsync(cancellationToken).ConfigureAwait(false);
			long was = BytesOf(before);
			bool appends = (options & (SshSftpOpenOptions.Append | SshSftpOpenOptions.AtomicAppend)) != 0;
			long from = appends ? was : offset;
			long end = from > long.MaxValue - data.Length ? long.MaxValue : from + data.Length;

			await files.ResizeAsync(
				before,
				Math.Max(was, end),
				() => file.WriteAsync(offset, data, cancellationToken),
				() => file.GetAttributesAsync(CancellationToken.None),
				cancellationToken).ConfigureAwait(false);
		}

		public ValueTask<SshSftpAttributes> GetAttributesAsync(CancellationToken cancellationToken = default) =>
			file.GetAttributesAsync(cancellationToken);

		public async ValueTask SetAttributesAsync(SshSftpAttributes attributes, CancellationToken cancellationToken = default)
		{
			if (attributes.Size is not ulong size)
			{
				await file.SetAttributesAsync(attributes, cancellationToken).ConfigureAwait(false);

				return;
			}

			long wanted = (long)Math.Min(size, long.MaxValue);
			using IDisposable held = await files.HoldForSizeAsync(path, file, wanted, cancellationToken).ConfigureAwait(false);
			await files.ResizeAsync(
				await file.GetAttributesAsync(cancellationToken).ConfigureAwait(false),
				wanted,
				() => file.SetAttributesAsync(attributes, cancellationToken),
				() => file.GetAttributesAsync(CancellationToken.None),
				cancellationToken).ConfigureAwait(false);
		}

		public ValueTask LockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken = default) =>
			file.LockAsync(offset, length, modes, cancellationToken);

		public ValueTask UnlockAsync(long offset, long length, CancellationToken cancellationToken = default) =>
			file.UnlockAsync(offset, length, cancellationToken);

		// A file that goes when it is closed is freed once its name is seen to be gone.
		public async ValueTask DisposeAsync()
		{
			if ((options & SshSftpOpenOptions.DeleteOnClose) == 0)
			{
				await file.DisposeAsync().ConfigureAwait(false);

				return;
			}

			IDisposable held;

			try
			{
				held = await files.Quota.HoldNamesAsync(files.Quota.Session, path).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				// The session is over and a change of the name does not end: the file goes, and its room is found to be free
				// when the user is counted anew.
				files.Quota.CountAnewLater();
				await file.DisposeAsync().ConfigureAwait(false);

				return;
			}

			using (held)
			{
				SshSftpAttributes? before;

				// The file is closed whether or not the user can be counted.
				try
				{
					SshSftpAttributes? named = await files.FindAsync(path, CancellationToken.None).ConfigureAwait(false);
					before = named is null ? null : await HeldByAsync(file, named).ConfigureAwait(false);
					await files.Quota.HoldAsync(0, 0, CancellationToken.None).ConfigureAwait(false);
				}
				finally
				{
					await file.DisposeAsync().ConfigureAwait(false);
				}

				if (before is not null && await files.FindAsync(path, CancellationToken.None).ConfigureAwait(false) is null)
				{
					await files.Quota.FreeAsync(BytesOf(before), 1).ConfigureAwait(false);
				}
			}
		}
	}
}
