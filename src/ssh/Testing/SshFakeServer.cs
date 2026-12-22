// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing;

/// <summary>A server that answers from a script, for tests of code that uses a client.</summary>
/// <remarks>
/// <para>
/// It has a host key of its own, made when it starts and kept in memory, which a client has to be told to trust. It is
/// reached in memory only and has no way to listen on an address. What the script does not name is refused and
/// recorded.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshFakeServer : IAsyncDisposable
{
	private SshFakeServer()
	{
	}

	/// <summary>Gets the host key.</summary>
	/// <value>The public key of this instance.</value>
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public SshPublicKey HostKey => throw new NotImplementedException();

	/// <summary>Gets what a client connects with.</summary>
	/// <value>The connector of the in-memory connections to this server.</value>
	public ISshCarrierConnector Connector => throw new NotImplementedException();
#pragma warning restore CA1065

	/// <summary>Gets the authentication requests so far.</summary>
	/// <value>In the order they came.</value>
	public IReadOnlyList<SshFakeAuthentication> Authentications { get; } = [];

	/// <summary>Gets the commands asked for so far.</summary>
	/// <value>In the order they came.</value>
	public IReadOnlyList<SshFakeCommand> Commands { get; } = [];

	/// <summary>Makes a server and starts it.</summary>
	/// <param name="link">How its connections treat the bytes; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the server, which the caller disposes.</returns>
	public static ValueTask<SshFakeServer> StartAsync(SshTestLinkOptions? link = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Accepts a user with a password.</summary>
	/// <param name="userName">The user.</param>
	/// <param name="password">The password.</param>
	/// <returns>This server.</returns>
	public SshFakeServer AcceptPassword(string userName, string password) => throw new NotImplementedException();

	/// <summary>Answers a command.</summary>
	/// <param name="command">The command, matched exactly.</param>
	/// <param name="output">What it writes to its standard output, in UTF-8.</param>
	/// <param name="exitStatus">Its exit status.</param>
	/// <returns>This server.</returns>
	public SshFakeServer AnswerCommand(string command, string output, uint exitStatus = 0) => throw new NotImplementedException();

	/// <summary>Starts a command and never ends it.</summary>
	/// <param name="command">The command, matched exactly.</param>
	/// <returns>This server.</returns>
	public SshFakeServer HoldCommand(string command) => throw new NotImplementedException();

	/// <summary>Closes every connection. Pending calls of a client fail with <see cref="SshException"/>.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public ValueTask DisposeAsync() => throw new NotImplementedException();
#pragma warning restore CA1065
}
