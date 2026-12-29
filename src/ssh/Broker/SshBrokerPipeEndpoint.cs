// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace GoldBull.Ssh.Broker;

/// <summary>Where the broker takes its clients.</summary>
internal interface ISshBrokerListener : IAsyncDisposable
{
	/// <summary>Waits for the next client. The caller owns the stream.</summary>
	ValueTask<Stream> AcceptAsync(CancellationToken cancellationToken);
}

/// <summary>The endpoint as a named pipe of the current user, made with the named pipes of the Win32 API.</summary>
/// <remarks>Specification: none (GoldBull design); <c>docs/dev/ssh/broker.md</c>.</remarks>
[SupportedOSPlatform("windows")]
internal static class SshBrokerPipeEndpoint
{
	private const string PREFIX = @"\\.\pipe\";

	/// <summary>Gets the security identifier of the current user.</summary>
	public static SecurityIdentifier CurrentUser()
	{
		using WindowsIdentity current = WindowsIdentity.GetCurrent();

		return current.User ?? throw new SshBrokerException("The current user has no security identifier.");
	}

	public static string DefaultName() => "goldbull-ssh-broker-" + CurrentUser().Value;

	/// <summary>The name of a pipe of this computer, with or without its prefix.</summary>
	public static string Name(string endpoint)
	{
		string name = endpoint.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase) ? endpoint[PREFIX.Length..] : endpoint;

		return name.Length > 0 && name.IndexOfAny(['\\', '/']) < 0 ? name : throw new SshBrokerException("The endpoint is not the name of a pipe of this computer.");
	}

	/// <summary>Takes the name as the first instance of the pipe.</summary>
	public static SshBrokerPipeListener Listen(string name)
	{
		PipeSecurity security = new();
		SecurityIdentifier user = CurrentUser();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));

		// A client on another machine arrives with the network identity, whoever it says it is.
		security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));

		// Set, because an elevated process would give the pipe to the administrators otherwise.
		security.SetOwner(user);

		return new SshBrokerPipeListener(name, security);
	}

	/// <summary>Connects and lets the other end learn who connects, without acting as that user.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the pipe; disposed on failure.")]
	public static async ValueTask<Stream> ConnectAsync(string name, CancellationToken cancellationToken)
	{
		NamedPipeClientStream pipe = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);

		try
		{
			await pipe.ConnectAsync(SshBrokerProtocol.ConnectTime, cancellationToken).ConfigureAwait(false);

			return pipe;
		}
		catch (Exception exception)
		{
			await pipe.DisposeAsync().ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();

			throw new SshBrokerException("No broker answers at the endpoint.", exception);
		}
	}
}

/// <summary>The instances of the pipe. There is one at any time until it is disposed, so the name is never free.</summary>
[SupportedOSPlatform("windows")]
internal sealed class SshBrokerPipeListener : ISshBrokerListener
{
	// A write then completes without waiting for its read, as on a socket, and what was written stays readable after a close.
	private const int BUFFER = 64 * 1024;

	private readonly string _name;
	private readonly PipeSecurity _security;
	private readonly Lock _gate = new();
	private NamedPipeServerStream? _next;

	public SshBrokerPipeListener(string name, PipeSecurity security)
	{
		_name = name;
		_security = security;

		try
		{
			_next = Create(first: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new SshBrokerException("The name of the endpoint is taken.", exception);
		}
	}

	public async ValueTask<Stream> AcceptAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			NamedPipeServerStream pipe = Current();
			bool connected = false;

			try
			{
				await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
				connected = true;
			}
			catch (IOException)
			{
				// A client that left before it was taken: the next instance takes over.
			}

			lock (_gate)
			{
				ObjectDisposedException.ThrowIf(_next is null, this);

				// The new instance is made before the old one goes, so that the name is never free.
				_next = Create(first: false);
			}

			if (connected)
			{
				return pipe;
			}

			await pipe.DisposeAsync().ConfigureAwait(false);
		}
	}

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
			await next.DisposeAsync().ConfigureAwait(false);
		}
	}

	private NamedPipeServerStream Current()
	{
		lock (_gate)
		{
			return _next ?? throw new ObjectDisposedException(nameof(SshBrokerPipeListener));
		}
	}

	private NamedPipeServerStream Create(bool first) => NamedPipeServerStreamAcl.Create(
		_name,
		PipeDirection.InOut,
		NamedPipeServerStream.MaxAllowedServerInstances,
		PipeTransmissionMode.Byte,
		first ? PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance : PipeOptions.Asynchronous,
		BUFFER,
		BUFFER,
		_security);
}
