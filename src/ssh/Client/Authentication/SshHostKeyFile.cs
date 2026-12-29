// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>Reads the private key of a host, and only from a file that ordinary users cannot read.</summary>
/// <remarks>
/// <para>
/// The permissions are those of the open file. On Unix no right of the group or of others may be set. On Windows only
/// the owner, the current user, the system and the administrators may be granted the right to read.
/// </para>
/// <para>
/// Specification: RFC 4252 section 9.
/// </para>
/// </remarks>
internal static class SshHostKeyFile
{
	private const UnixFileMode OTHERS = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

	public static async ValueTask<ISshPrivateKey> ReadAsync(
		string path,
		ISshRegistry registry,
		ReadOnlyMemory<char> passphrase,
		CancellationToken cancellationToken)
	{
		int maximum = new SshKeyFileOptions().MaximumFileSize;
		byte[] content = GC.AllocateArray<byte>(maximum + 1, pinned: true);
		char[] text = GC.AllocateArray<char>(maximum + 1, pinned: true);

		try
		{
			int length;

			try
			{
				FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.Asynchronous);

				await using (stream.ConfigureAwait(false))
				{
					RequireOwnerOnly(stream, path);
					length = await stream.ReadAtLeastAsync(content, content.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
				}
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				throw new SshKeyException($"'{path}' cannot be read.", exception);
			}

			if (length > maximum)
			{
				throw new SshKeyException($"'{path}' is larger than {maximum} bytes.") { Failure = SshKeyFailure.LimitExceeded };
			}

			// A key file is PEM, which is ASCII, so it holds no more characters than bytes.
			int characters = Encoding.UTF8.GetChars(content.AsSpan(0, length), text);

			try
			{
				return SshPrivateKeyFile.Parse(text.AsSpan(0, characters), registry, passphrase.Span);
			}
			catch (SshKeyException exception)
			{
				throw new SshKeyException($"'{path}' cannot be read as a private key.", exception) { Failure = exception.Failure };
			}
		}
		finally
		{
			CryptographicOperations.ZeroMemory(content);
			text.AsSpan().Clear();
		}
	}

	private static void RequireOwnerOnly(FileStream stream, string path)
	{
		if (OperatingSystem.IsWindows() ? OthersMayRead(stream) : (File.GetUnixFileMode(stream.SafeFileHandle) & OTHERS) != 0)
		{
			throw new SshKeyException($"'{path}' can be read by other users. Leave it to its owner and the administrators.")
			{
				Failure = SshKeyFailure.UnsafePermissions,
			};
		}
	}

	[SupportedOSPlatform("windows")]
	private static bool OthersMayRead(FileStream stream)
	{
		FileSecurity security = stream.GetAccessControl();
		using WindowsIdentity current = WindowsIdentity.GetCurrent();
		IdentityReference? owner = security.GetOwner(typeof(SecurityIdentifier));

		foreach (FileSystemAccessRule rule in security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
		{
			SecurityIdentifier identity = (SecurityIdentifier)rule.IdentityReference;

			if (rule.AccessControlType == AccessControlType.Allow
				&& (rule.FileSystemRights & FileSystemRights.ReadData) != 0
				&& !rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)
				&& !(owner is SecurityIdentifier account && identity.Equals(account))
				&& !(current.User is SecurityIdentifier self && identity.Equals(self))
				&& !identity.IsWellKnown(WellKnownSidType.LocalSystemSid)
				&& !identity.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid))
			{
				return true;
			}
		}

		return false;
	}
}
