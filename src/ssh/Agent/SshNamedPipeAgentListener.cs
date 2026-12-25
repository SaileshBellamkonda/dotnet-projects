// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// An agent endpoint on a Windows named pipe that only the current user can reach.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 6 and 10.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class SshNamedPipeAgentListener : ISshAgentListener
{
	private const string PREFIX = @"\\.\pipe\";

	private readonly string _name;
	private readonly PipeSecurity _security = new();
	private readonly CancellationTokenSource _stop = new();
	private readonly Lock _gate = new();

	// The instance the next client connects to. There is one at any time, so the name stays taken.
	private NamedPipeServerStream? _next;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshNamedPipeAgentListener"/> class, which listens from then on.
	/// </summary>
	/// <param name="pipeName">The name of the pipe; <see langword="null"/> for a name no one else has.</param>
	/// <exception cref="IOException">
	/// Thrown when the pipe cannot be made, for one because the name is taken, or its access cannot be limited to the
	/// current user.
	/// </exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever fails, no pipe is opened.")]
	public SshNamedPipeAgentListener(string? pipeName = null)
	{
		_name = pipeName is null ? "sshagent" + RandomNumberGenerator.GetHexString(32, lowercase: true)
			: pipeName.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase) ? pipeName[PREFIX.Length..]
			: pipeName;
		Address = PREFIX + _name;

		try
		{
			using WindowsIdentity current = WindowsIdentity.GetCurrent();
			SecurityIdentifier user = current.User ?? throw new IOException("The current user has no security identifier.");
			_security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
			_security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
			_security.SetOwner(user);
			_next = Create(first: true);
		}
		catch (Exception exception)
		{
			_stop.Dispose();

			throw new IOException("The agent pipe could not be made with access for the current user only.", exception);
		}
	}

	/// <inheritdoc/>
	public string Address { get; }

	/// <inheritdoc/>
	public async ValueTask<ISshDuplex> AcceptAsync(CancellationToken cancellationToken = default)
	{
		while (true)
		{
			NamedPipeServerStream pipe;
			CancellationTokenSource either;

			lock (_gate)
			{
				ObjectDisposedException.ThrowIf(_next is null, this);
				pipe = _next;
				either = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, cancellationToken);
			}

			bool connected = false;

			using (either)
			{
				try
				{
					await pipe.WaitForConnectionAsync(either.Token).ConfigureAwait(false);
					connected = true;
				}
				catch (Exception) when (IsDisposed)
				{
					throw new ObjectDisposedException(nameof(SshNamedPipeAgentListener));
				}
				catch (IOException)
				{
					// A client that left before it was taken: the next instance takes over.
				}
			}

			lock (_gate)
			{
				ObjectDisposedException.ThrowIf(_next is null, this);

				// The new instance is made before the old one goes, so that the name is never free.
				_next = Create(first: false);
			}

			if (connected)
			{
				return new SshAgentStream(pipe, socket: null);
			}

			await pipe.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		NamedPipeServerStream? next;

		lock (_gate)
		{
			next = _next;
			_next = null;
		}

		if (next is not null)
		{
			await _stop.CancelAsync().ConfigureAwait(false);
			await next.DisposeAsync().ConfigureAwait(false);
			_stop.Dispose();
		}
	}

	private bool IsDisposed
	{
		get
		{
			lock (_gate)
			{
				return _next is null;
			}
		}
	}

	// The first instance fails when someone else has a pipe of the name, whose clients would be theirs.
	private NamedPipeServerStream Create(bool first) => NamedPipeServerStreamAcl.Create(
		_name,
		PipeDirection.InOut,
		NamedPipeServerStream.MaxAllowedServerInstances,
		PipeTransmissionMode.Byte,
		first ? PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance : PipeOptions.Asynchronous,
		inBufferSize: 0,
		outBufferSize: 0,
		_security);
}
