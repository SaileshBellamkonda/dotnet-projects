// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

using GoldBull.Ssh.Keys;

using static GoldBull.Ssh.Server.Accounts.Windows.SshWindowsAccountsNative;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Writes the key files of one user, below the profile folder of that user only.</summary>
/// <remarks>
/// <para>
/// The caller is a process of the user, so the system decides what may be written. Folders are reached and checked as
/// <see cref="SshWindowsKeyFileAccess"/> does, and held while a file in them is changed. A missing folder below the profile
/// folder, and every new file, is made with a protected access list that admits the user and the system only. New content
/// is written to a new file beside the target, flushed, and put in its place with MoveFileEx, so that a failure leaves the
/// old file. Writers of one file wait for each other with a lock file beside it that is opened without sharing
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-movefileexw">MoveFileEx</see>).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
/// <param name="user">The user whose files are written; the process runs as that user.</param>
/// <param name="profile">The profile folder of the user, a local path.</param>
/// <param name="maximum">The most bytes of a file that are read.</param>
[SupportedOSPlatform("windows")]
internal sealed class SshWindowsKeyWriter(SecurityIdentifier user, string profile, int maximum) : ISshKeyFileAccess
{
	private const int SHARING_VIOLATION_RESULT = unchecked((int)0x80070020);

	// A reader of a login holds the file for a moment, which the replacement has to wait out.
	private const int REPLACE_TRIES = 100;

	private static readonly TimeSpan Retry = TimeSpan.FromMilliseconds(20);

	private readonly SshWindowsKeyFileAccess _files = new(user, profile, maximum);

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when a folder or the file is refused or cannot be opened.</exception>
	public ValueTask<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
		_files.OpenReadAsync(path, cancellationToken);

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when a folder or the lock file is refused.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the lock it is given.")]
	public async ValueTask<IAsyncDisposable> LockAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		string gate = path + ".lock";

		using (Folder(path, make: true))
		{
			while (true)
			{
				cancellationToken.ThrowIfCancellationRequested();
				FileStream held;

				try
				{
					held = Create(gate, FileMode.OpenOrCreate, FileShare.None);
				}
				catch (IOException exception) when (exception.HResult == SHARING_VIOLATION_RESULT)
				{
					await Task.Delay(Retry, cancellationToken).ConfigureAwait(false);

					continue;
				}
				catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
				{
					throw new SshKeyException($"'{path}' cannot be locked: {exception.Message}", exception);
				}

				try
				{
					// A link would have been followed, which leaves the name the handle has.
					_files.Verify(held.SafeFileHandle, gate);
				}
				catch
				{
					await held.DisposeAsync().ConfigureAwait(false);

					throw;
				}

				// Closing the handle releases the lock.
				return held;
			}
		}
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when the file is refused or cannot be written.</exception>
	public async ValueTask ReplaceAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		cancellationToken.ThrowIfCancellationRequested();

		using (Folder(path, make: false))
		{
			_files.DemandReplaceable(path);
			string temporary = $"{path}.{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8))}.tmp";
			bool moved = false;

			try
			{
				FileStream file = Create(temporary, FileMode.CreateNew, FileShare.None);

				await using (file.ConfigureAwait(false))
				{
					_files.Verify(file.SafeFileHandle, temporary);
					await file.WriteAsync(content, cancellationToken).ConfigureAwait(false);
					await file.FlushAsync(cancellationToken).ConfigureAwait(false);
					RandomAccess.FlushToDisk(file.SafeFileHandle);
				}

				await MoveAsync(temporary, path, cancellationToken).ConfigureAwait(false);
				moved = true;
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				throw new SshKeyException($"'{path}' cannot be written: {exception.Message}", exception);
			}
			finally
			{
				if (!moved)
				{
					Remove(temporary);
				}
			}
		}
	}

	private static async Task MoveAsync(string from, string to, CancellationToken cancellationToken)
	{
		for (int tries = 1; !MoveFile(from, to, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH); tries++)
		{
			int error = Marshal.GetLastPInvokeError();

			if (error is not (ERROR_ACCESS_DENIED or ERROR_SHARING_VIOLATION) || tries >= REPLACE_TRIES)
			{
				throw new IOException(Describe("MoveFileEx", error));
			}

			await Task.Delay(Retry, cancellationToken).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What cannot be removed is left; the failure that led here is thrown.")]
	private static void Remove(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// Left.
		}
	}

	private IDisposable Folder(string path, bool make) =>
		_files.Hold(Path.GetDirectoryName(path)!, make ? MakeFolder : null)
			?? throw new SshKeyException($"The folder of '{path}' is not there.") { Failure = SshKeyFailure.Unspecified };

	private void MakeFolder(string path)
	{
		DirectorySecurity security = new();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.SetOwner(user);

		foreach (SecurityIdentifier admitted in Admitted())
		{
			security.AddAccessRule(new FileSystemAccessRule(
				admitted,
				FileSystemRights.FullControl,
				InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
				PropagationFlags.None,
				AccessControlType.Allow));
		}

		try
		{
			new DirectoryInfo(path).Create(security);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new SshKeyException($"'{path}' cannot be made: {exception.Message}", exception);
		}
	}

	private FileStream Create(string path, FileMode mode, FileShare share)
	{
		FileSecurity security = new();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.SetOwner(user);

		foreach (SecurityIdentifier admitted in Admitted())
		{
			security.AddAccessRule(new FileSystemAccessRule(admitted, FileSystemRights.FullControl, AccessControlType.Allow));
		}

		// The security applies to a file that is made, not to one that is there.
		return new FileInfo(path).Create(
			mode,
			FileSystemRights.ReadData | FileSystemRights.Write | FileSystemRights.ReadAttributes | FileSystemRights.ReadPermissions,
			share, bufferSize: 4096, FileOptions.None, security);
	}

	private SecurityIdentifier[] Admitted() => [user, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, domainSid: null)];
}
