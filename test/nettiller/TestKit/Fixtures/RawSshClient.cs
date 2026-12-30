// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Authentication;
using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;

using Microsoft.Extensions.DependencyInjection;

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// A plain client of the SSH library with a password login, with no NetTiller code in between: the control of the tests that show what a server really sends, and the client of the tests of the
/// test servers. It trusts any host key and logs nothing.
/// </summary>
internal sealed class RawSshClient : IAsyncDisposable
{
	private const string CLIENT_NAME = "RawSshClient";

	private static readonly TimeSpan _disconnectWait = TimeSpan.FromSeconds(10);

	private readonly ServiceProvider _services;

	private RawSshClient(ServiceProvider services, ISshConnection connection)
	{
		_services = services;
		Connection = connection;
	}

	/// <summary>Gets the connection.</summary>
	/// <value>The library connection.</value>
	internal ISshConnection Connection { get; }

	/// <summary>Connects and logs in.</summary>
	/// <param name="host">The host.</param>
	/// <param name="port">The port.</param>
	/// <param name="user">The user.</param>
	/// <param name="password">The password.</param>
	/// <param name="cancellationToken">A token that abandons the connect.</param>
	/// <returns>The connected client.</returns>
	internal static async Task<RawSshClient> ConnectAsync(string host, int port, string user, string password, CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		_ = services.AddSshClient(CLIENT_NAME);
		ServiceProvider provider = services.BuildServiceProvider();
		try
		{
			Login login = new(password);
			SshConnectionIdentity identity = new()
			{
				HostName = host,
				Port = port,
				UserName = user,
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(login)] },
				HostTrust = new SshHostTrust { Verifier = login },
			};
			ISshConnection connection = await provider.GetRequiredKeyedService<ISshClient>(CLIENT_NAME).ConnectAsync(identity, cancellationToken).ConfigureAwait(false);
			return new RawSshClient(provider, connection);
		}
		catch
		{
			await provider.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Connects to a server that drops the connection and returns the description of the disconnect the library was given: what a client can learn of what the server sent.</summary>
	/// <param name="host">The host.</param>
	/// <param name="port">The port.</param>
	/// <param name="user">The user.</param>
	/// <param name="password">The password.</param>
	/// <param name="cancellationToken">A token that abandons the connect and the wait.</param>
	/// <returns>The description of the disconnect, or an empty text when the library was given none within ten seconds.</returns>
	internal static async Task<string> ReadDisconnectTextAsync(string host, int port, string user, string password, CancellationToken cancellationToken)
	{
		try
		{
			await using RawSshClient client = await ConnectAsync(host, port, user, password, cancellationToken).ConfigureAwait(false);
			await client.Connection.Closed.WaitAsync(_disconnectWait, cancellationToken).ConfigureAwait(false);
			return (client.Connection as ISshDroppableConnection)?.Disconnection?.Description ?? string.Empty;
		}
		catch (SshDisconnectedException failure)
		{
			return failure.Disconnect?.Description ?? string.Empty;
		}
		catch (TimeoutException)
		{
			return string.Empty;
		}
	}

	/// <summary>Opens a session and starts the interactive shell on a pseudo-terminal.</summary>
	/// <param name="cancellationToken">A token that abandons the open.</param>
	/// <returns>The shell.</returns>
	internal async Task<RawSshShell> OpenShellAsync(CancellationToken cancellationToken)
	{
		LibraryChannel channel = await Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: cancellationToken).ConfigureAwait(false);
		SshSessionRequest terminal = new() { Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24) } };
		_ = await Sessions.StartShellAsync(channel, terminal, cancellationToken).ConfigureAwait(false);
		return new RawSshShell(channel.Stream);
	}

	/// <summary>Opens a session and starts a command.</summary>
	/// <param name="command">The command.</param>
	/// <param name="cancellationToken">A token that abandons the open.</param>
	/// <returns>The stream of the command.</returns>
	internal async Task<Stream> StartCommandAsync(string command, CancellationToken cancellationToken)
	{
		LibraryChannel channel = await Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await Sessions.StartCommandAsync(channel, command, cancellationToken: cancellationToken).ConfigureAwait(false);
		return channel.Stream;
	}

	/// <summary>Ends the connection with a disconnect message.</summary>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the connection ended.</returns>
	internal Task DisconnectAsync(CancellationToken cancellationToken) => Connection.DisconnectAsync(cancellationToken: cancellationToken).AsTask();

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Connection.DisposeAsync().ConfigureAwait(false);
		await _services.DisposeAsync().ConfigureAwait(false);
	}

	private ISshSessionClient Sessions => _services.GetRequiredKeyedService<ISshSessionClient>(CLIENT_NAME);

	private sealed class Login(string password) : ISshPasswordProvider, ISshHostKeyVerifier
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(password.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);

		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}

/// <summary>
/// The interactive shell of a <see cref="RawSshClient"/>.
/// </summary>
/// <param name="stream">The stream of the shell.</param>
internal sealed class RawSshShell(Stream stream)
{
	private readonly StringBuilder _received = new();

	private int _consumed;

	/// <summary>Writes text to the shell.</summary>
	/// <param name="text">The text.</param>
	/// <param name="cancellationToken">A token that abandons the write.</param>
	/// <returns>A task that completes when the text is on its way.</returns>
	internal async Task WriteAsync(string text, CancellationToken cancellationToken)
	{
		await stream.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads until the output that was not expected before holds a text.</summary>
	/// <param name="marker">The text.</param>
	/// <param name="limit">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The output up to the end of the text, or <see langword="null"/> when the channel ended or the time elapsed first.</returns>
	internal async Task<string?> ExpectAsync(string marker, TimeSpan limit, CancellationToken cancellationToken)
	{
		using CancellationTokenSource bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		bounded.CancelAfter(limit);
		byte[] buffer = new byte[4096];
		try
		{
			while (true)
			{
				string pending = _received.ToString(_consumed, _received.Length - _consumed);
				int at = pending.IndexOf(marker, StringComparison.Ordinal);
				if (at >= 0)
				{
					_consumed += at + marker.Length;
					return pending[..(at + marker.Length)];
				}

				int read = await stream.ReadAsync(buffer, bounded.Token).ConfigureAwait(false);
				if (read <= 0)
				{
					return null;
				}

				_ = _received.Append(Encoding.UTF8.GetString(buffer, 0, read));
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return null;
		}
	}
}
