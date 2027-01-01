// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// What the in-process SSH server accepts and how it behaves; every property has a default that makes a plain login with <see cref="DEFAULT_USER"/> and <see cref="DEFAULT_PASSWORD"/> work.
/// </summary>
internal sealed class CarrierServerOptions
{
	/// <summary>The user name every scenario logs in with unless it says otherwise.</summary>
	internal const string DEFAULT_USER = "netops";

	/// <summary>The password of <see cref="DEFAULT_USER"/>.</summary>
	internal const string DEFAULT_PASSWORD = "s3cret-Passw0rd";

	/// <summary>Gets the host key the server presents.</summary>
	/// <value>A fresh key by default.</value>
	internal HostKeyMaterial HostKey { get; init; } = HostKeyMaterial.Create();

	/// <summary>Gets the accounts that may log in with a password, by user name.</summary>
	/// <value>The default user, by default.</value>
	internal Dictionary<string, string> Accounts { get; } = new(StringComparer.Ordinal) { [DEFAULT_USER] = DEFAULT_PASSWORD };

	/// <summary>Gets the public keys that may log in, by user name.</summary>
	/// <value>Empty by default (public-key authentication then always fails).</value>
	internal Dictionary<string, List<byte[]>> AuthorizedKeys { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the idle time after which the server sends a keep-alive probe of its own, three unanswered probes ending the session.</summary>
	/// <value><see langword="null"/> (no probes) by default.</value>
	internal TimeSpan? KeepaliveIdle { get; init; }

	/// <summary>Gets the decision whether a <c>direct-tcpip</c> channel to a host and port is allowed.</summary>
	/// <value>Everything is refused by default.</value>
	internal Func<string, int, bool> ForwardAllowed { get; init; } = static (_, _) => false;

	/// <summary>Gets the lines the interactive shell prints before its first prompt.</summary>
	/// <value>Nothing by default.</value>
	internal string ShellBanner { get; init; } = string.Empty;

	/// <summary>Gets a handler that is offered every exec request before the built-in commands.</summary>
	/// <value><see langword="null"/> (the built-in commands only) by default. The handler returns the task that serves the channel when it takes it and <see langword="null"/> when it does not; it is called with the channel, the command text and a token that ends with the server.</value>
	internal Func<LibraryChannel, string, CancellationToken, Task?>? ExecHandler { get; init; }

	/// <summary>Gets how many channels one connection may carry at once, the shell included.</summary>
	/// <value><see langword="null"/> (no limit) by default. A device of the Cisco IOS family accepts one: the request of a further channel on a connection that carries a shell is refused and the channel is ended.</value>
	internal int? MaxChannelsPerConnection { get; init; }

	/// <summary>Gets whether an exec request is refused and its channel left open and silent.</summary>
	/// <value><see langword="false"/> by default. When <see langword="true"/> the server answers every exec request with a channel failure and does nothing else: it neither reads the command nor ends the channel, which is how a device that rejects the command looks to a client whose SSH library ignores the answer to the request.</value>
	internal bool RefuseExecAndStaySilent { get; init; }

	/// <summary>Gets whether the interactive shell is raw: it prints no banner and no prompt, interprets no command, and only records the bytes it receives, which the transport contract drives through <see cref="CarrierServer.Shell"/>.</summary>
	/// <value><see langword="false"/> by default (the scripted shell with its commands).</value>
	internal bool RawShell { get; init; }
}
