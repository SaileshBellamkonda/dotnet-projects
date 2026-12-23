// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Policy;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// Turns a path of the client into the one that is used, and asks the path policies of the server about each use of it.
/// </summary>
/// <remarks>
/// <para>
/// The policies combine as authorization policies do: one that refuses, or fails, denies, and what none of them allows
/// is denied too. Approval cannot be asked for here, so a policy that wants it denies.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 6.2.
/// </para>
/// </remarks>
internal sealed class SshSftpServerAccess(
	ISshSftpFileSystem files,
	IReadOnlyList<ISshPathPolicy> policies,
	SshAuthenticatedUser user,
	ISshConnection connection,
	ILogger logger)
{
	private const int LONGEST_PATH = 4096;

	public string UserName => user.UserName;

	/// <summary>Makes a path of the client absolute, and refuses one that no file system is to see.</summary>
	/// <exception cref="SshSftpException">Thrown when the path holds a null character or is too long.</exception>
	public string Absolute(string path)
	{
		string absolute = path.Length == 0 ? files.HomeDirectory
			: path[0] == '/' ? path
			: $"{files.HomeDirectory.TrimEnd('/')}/{path}";
		RefuseUnusable(absolute);

		return absolute;
	}

	/// <summary>Refuses a text no file system is to be given as a path.</summary>
	/// <exception cref="SshSftpException">
	/// Thrown when it holds a null character, which ends a name early for a system that is given it, or is too long.
	/// </exception>
	public static void RefuseUnusable(string path)
	{
		if (path.Contains('\0', StringComparison.Ordinal))
		{
			throw new SshSftpException("A path holds a null character.") { Status = SshSftpStatusCode.BadMessage };
		}

		if (path.Length > LONGEST_PATH)
		{
			throw new SshSftpException("The path is too long.") { Status = SshSftpStatusCode.InvalidFilename };
		}
	}

	/// <summary>Passes when the user may use a resolved path in a way.</summary>
	/// <exception cref="SshSftpException">Thrown with <see cref="SshSftpStatusCode.PermissionDenied"/> otherwise.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A policy that fails denies.")]
	public async ValueTask DemandAsync(string path, SshPathOperation operation, CancellationToken cancellationToken)
	{
		SshPathRequest asked = new() { User = user, Connection = connection, Path = path, Operation = operation };
		bool granted = false;

		foreach (ISshPathPolicy policy in policies)
		{
			SshAuthorizationDecision decision;

			try
			{
				decision = await policy.AuthorizeAsync(asked, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				SshSftpServerLog.PolicyFailed(logger, exception.GetType().Name);

				throw Denied();
			}

			if (decision is not (SshAuthorizationDecision.Abstain or SshAuthorizationDecision.Allow))
			{
				throw Denied();
			}

			granted |= decision == SshAuthorizationDecision.Allow;
		}

		if (!granted)
		{
			throw Denied();
		}
	}

	public static SshSftpException Denied() => new("Permission denied.") { Status = SshSftpStatusCode.PermissionDenied };
}
