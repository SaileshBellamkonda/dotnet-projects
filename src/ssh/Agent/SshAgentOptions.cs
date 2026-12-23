// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The settings of an <see cref="SshAgent"/>.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 5 and 10.
/// </para>
/// </remarks>
public sealed class SshAgentOptions
{
	/// <summary>Gets or sets the clock of key lifetimes and of the delay after a wrong passphrase.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets what asks the user before a key added with the confirm constraint signs.</summary>
	/// <value><see langword="null"/>, the default: such a key then signs nothing.</value>
	public ISshAgentConfirmation? Confirmation { get; set; }

	/// <summary>Gets the extensions of the agent beside the built-in <c>query</c>.</summary>
	/// <value>Empty by default.</value>
	public IList<ISshAgentExtension> Extensions { get; } = [];

	/// <summary>Gets what loads keys of tokens, such as smart cards.</summary>
	/// <value>Empty by default: the agent then loads no library for a client.</value>
	public IList<ISshAgentTokenProvider> TokenProviders { get; } = [];

	/// <summary>Gets or sets the longest message the agent reads.</summary>
	/// <value>In bytes, without the length field; 256 KiB by default.</value>
	public int MaximumMessageLength { get; set; } = 256 * 1024;

	/// <summary>Gets or sets how many keys the agent holds at most.</summary>
	/// <value>
	/// 2048 by default. A key is also refused when the list of all keys would be longer than
	/// <see cref="MaximumMessageLength"/>.
	/// </value>
	public int MaximumIdentities { get; set; } = 2048;

	/// <summary>Gets or sets how many connections the agent serves at once.</summary>
	/// <value>128 by default. A connection beyond it is closed.</value>
	public int MaximumConnections { get; set; } = 128;

	/// <summary>Gets or sets where the agent logs.</summary>
	/// <value><see langword="null"/>, the default, to log nothing.</value>
	public ILogger? Logger { get; set; }

	/// <summary>Gets or sets what redacts the classified values of a log record.</summary>
	/// <value>
	/// <see langword="null"/>, the default, for <see cref="RedactorProvider.Default"/>. The comment of a key often names a
	/// user and a host, so it is classified and a log shows only its tail.
	/// </value>
	public IRedactorProvider? Redactors { get; set; }
}
