// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Reaches an agent over a Windows named pipe.
/// </summary>
/// <remarks>
/// <para>
/// Only a pipe of this computer is taken. Its owner has to be the current user, the system account or the administrators,
/// since any user can create a pipe of a name that is free; another owner is refused before anything is sent. The agent
/// may act for the user while connected, as an agent that runs as a service does, but may not pass that on.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 6 and 10.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class SshNamedPipeAgentConnector : ISshAgentConnector
{
	private const string PREFIX = @"\\.\pipe\";

	// How long a pipe that does not exist yet, or has no free instance, is waited for.
	private static readonly TimeSpan ServerWait = TimeSpan.FromSeconds(5);

	private readonly string _name;

	/// <summary>Initializes a new instance of the <see cref="SshNamedPipeAgentConnector"/> class.</summary>
	/// <param name="path">The path of the pipe, such as <c>\\.\pipe\name</c>.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is not the path of a pipe.</exception>
	public SshNamedPipeAgentConnector(string path)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		if (!path.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase)
			|| path.Length == PREFIX.Length
			|| path.AsSpan(PREFIX.Length).Contains('\\'))
		{
			throw new ArgumentException("The path is not that of a pipe of this computer.", nameof(path));
		}

		_name = path[PREFIX.Length..];
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">
	/// Thrown when the agent cannot be reached or the pipe belongs to another user.
	/// </exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream owns the pipe; disposed on failure.")]
	public async ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default)
	{
		NamedPipeClientStream pipe = new(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Impersonation);

		try
		{
			await pipe.ConnectAsync(ServerWait, cancellationToken).ConfigureAwait(false);
			RequireTrustedOwner(pipe);

			return new SshAgentStream(pipe, socket: null);
		}
		catch (Exception exception) when (exception is TimeoutException or UnauthorizedAccessException)
		{
			await pipe.DisposeAsync().ConfigureAwait(false);

			throw new IOException("The pipe of the agent could not be reached.", exception);
		}
		catch
		{
			await pipe.DisposeAsync().ConfigureAwait(false);

			throw;
		}
	}

	private static void RequireTrustedOwner(NamedPipeClientStream pipe)
	{
		using WindowsIdentity current = WindowsIdentity.GetCurrent();

		if (pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner
			|| !(owner == current.User
				|| owner.IsWellKnown(WellKnownSidType.LocalSystemSid)
				|| owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)))
		{
			throw new IOException("The pipe of the agent belongs to another user.");
		}
	}
}
