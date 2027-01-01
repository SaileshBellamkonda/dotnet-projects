// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;

namespace GoldBull.Ssh.Models;

/// <summary>
/// The bounds one connection puts on what its peer can use up: packet sizes, channels, attempts and time.
/// </summary>
/// <remarks>
/// <para>
/// The libraries read the values when a connection is set up, so a later change reaches new connections only. Every
/// count, size and time set here is above zero, and the libraries refuse other values when they are configured.
/// Bounds that span connections, such as connection rates and lockout, are settings of the server.
/// </para>
/// <para>
/// Unlike the other models it is settable, so that configuration can bind it and verbs can change it. A connection
/// copies it, so a change to an instance in use reaches new connections only. Instances are not safe for changes from
/// several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4252 section 4; RFC 4253 sections 4.2, 6.1, 7 and 9; RFC 4254 sections 5 and 7.
/// </para>
/// </remarks>
public sealed class SshLimits
{
	/// <summary>Gets or sets the largest packet to accept, from the length field through the MAC.</summary>
	/// <value>
	/// In bytes; 256 KiB by default and at least 35000. It bounds the decompressed payload too.
	/// </value>
	public int MaximumPacketLength { get; set; } = 256 * 1024;

	/// <summary>Gets or sets the number of lines to accept before the identification string.</summary>
	/// <value>1024 by default.</value>
	public int MaximumIdentificationLines { get; set; } = 1024;

	/// <summary>Gets or sets the length of each of those lines.</summary>
	/// <value>In bytes, CR LF included; 8192 by default.</value>
	public int MaximumIdentificationLineLength { get; set; } = 8192;

	/// <summary>Gets or sets the number of ignore and debug messages to accept before authentication has succeeded.</summary>
	/// <value>16 by default. Messages that are answered with UNIMPLEMENTED count too.</value>
	public int MaximumIgnoredMessagesBeforeAuthentication { get; set; } = 16;

	/// <summary>Gets or sets the memory a peer can make the connection hold before authentication has succeeded.</summary>
	/// <value>In bytes; 1 MiB by default. It also bounds the lines a server sends before its identification.</value>
	public int MaximumHandshakeMemory { get; set; } = 1024 * 1024;

	/// <summary>Gets or sets the number of channels open at once.</summary>
	/// <value>
	/// 100 by default. A further open is refused. An open this side gave up before the answer is not counted, while at most
	/// this number of them wait for the peer. Handlers and subsystems that outlive their channel are counted too: with
	/// four times this number, plus <see cref="MaximumPendingChannelOpens"/>, still running, no further one is started.
	/// </value>
	public int MaximumChannels { get; set; } = 100;

	/// <summary>Gets or sets the number of channel opens from the peer that can wait for an answer.</summary>
	/// <value>16 by default.</value>
	public int MaximumPendingChannelOpens { get; set; } = 16;

	/// <summary>Gets or sets the number of global requests from the peer that can wait for an answer.</summary>
	/// <value>
	/// 64 by default. One more ends the connection. A request counts until its handler has returned and its reply is on its
	/// way, so this also bounds the handlers of global requests running at once.
	/// </value>
	public int MaximumPendingGlobalRequests { get; set; } = 64;

	/// <summary>Gets or sets the number of requests of one channel from the peer that can wait for an answer.</summary>
	/// <value>128 by default. The one being served counts. One more ends the connection.</value>
	public int MaximumPendingChannelRequests { get; set; } = 128;

	/// <summary>Gets or sets the data of the peer's requests, global and on channels, held while they wait.</summary>
	/// <value>
	/// In bytes; 1 MiB by default. More ends the connection. A request that nothing else waits beside is taken whatever
	/// its size, which <see cref="MaximumPacketLength"/> bounds.
	/// </value>
	public int MaximumPendingRequestBytes { get; set; } = 1024 * 1024;

	/// <summary>Gets or sets the number of answers to the peer that can wait to be sent.</summary>
	/// <value>4096 by default. They pile up when the peer does not read. One more ends the connection.</value>
	public int MaximumQueuedReplies { get; set; } = 4096;

	/// <summary>Gets or sets the number of environment variables one channel takes.</summary>
	/// <value>256 by default. A further one is answered with failure. A server's session settings can allow fewer.</value>
	public int MaximumChannelEnvironmentVariables { get; set; } = 256;

	/// <summary>Gets or sets the data a connection holds that its application has not read, over all channels.</summary>
	/// <value>
	/// In bytes; 16 MiB by default. Unread data and unused window together stay within it. Without flow control this side
	/// stops reading while more is unread, unless it waits for an answer of the peer, which lies behind that data; it then
	/// reads on, and ends the connection at twice this figure.
	/// </value>
	public long MaximumBufferedBytes { get; set; } = 16 * 1024 * 1024;

	/// <summary>Gets or sets the window to grant on a channel when its options give none.</summary>
	/// <value>In bytes; 1 MiB by default.</value>
	public uint DefaultWindowSize { get; set; } = 1024 * 1024;

	/// <summary>Gets or sets the largest data packet to accept on a channel when its options give none.</summary>
	/// <value>In bytes; 32 KiB by default.</value>
	public uint DefaultMaximumChannelPacketSize { get; set; } = 32 * 1024;

	/// <summary>Gets or sets the number of remote forwarding listeners a server holds for the connection.</summary>
	/// <value>16 by default.</value>
	public int MaximumForwardingListeners { get; set; } = 16;

	/// <summary>Gets or sets the number of channels that forwarded connections hold at once, both ways counted.</summary>
	/// <value>
	/// 64 by default, which leaves the rest of <see cref="MaximumChannels"/> to the channels of the application. A
	/// forwarded connection beyond it is closed. <see cref="SshChannelOptions.IsForwarding"/> says which channels count.
	/// </value>
	public int MaximumForwardingChannels { get; set; } = 64;

	/// <summary>Gets or sets the time without data after which a forwarded connection ends.</summary>
	/// <value>
	/// <see langword="null"/>, the default, for no limit of its own. It is as <see cref="ChannelIdleTimeout"/>, for the
	/// channels of forwarded connections only; where both are set the shorter one holds.
	/// </value>
	public TimeSpan? ForwardingIdleTimeout { get; set; }

	/// <summary>Gets or sets the number of failed authentication attempts.</summary>
	/// <value>20 by default.</value>
	public int MaximumAuthenticationAttempts { get; set; } = 20;

	/// <summary>Gets or sets the number of public key queries, which carry no signature.</summary>
	/// <value>20 by default.</value>
	public int MaximumPublicKeyQueries { get; set; } = 20;

	/// <summary>Gets or sets the number of re-exchanges a peer can start back to back in any 60 seconds.</summary>
	/// <value>
	/// 10 by default. A re-exchange after less than 1 MiB of data counts as back to back; before authentication has
	/// succeeded every re-exchange does.
	/// </value>
	public int MaximumPeerReExchangesPerMinute { get; set; } = 10;

	/// <summary>Gets or sets the data after which the keys are exchanged again.</summary>
	/// <value>In bytes; 1 GiB by default. A cipher can require an exchange sooner.</value>
	public long ReExchangeDataLimit { get; set; } = 1024L * 1024 * 1024;

	/// <summary>Gets or sets the time after which the keys are exchanged again.</summary>
	/// <value>One hour by default.</value>
	public TimeSpan ReExchangeInterval { get; set; } = TimeSpan.FromHours(1);

	/// <summary>Gets or sets the time the first key exchange may take from the start of the connection.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the time a later key exchange may take.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan ReExchangeTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the data queued for sending at which a send waits while a key exchange runs.</summary>
	/// <value>In bytes; 1 MiB by default.</value>
	public int MaximumQueuedBytes { get; set; } = 1024 * 1024;

	/// <summary>Gets or sets the time a server gives a client to authenticate.</summary>
	/// <value>2 minutes by default.</value>
	// Gap AUT-G23.
	public TimeSpan AuthenticationTimeout { get; set; } = TimeSpan.FromMinutes(2);

	/// <summary>Gets or sets the time to wait for the connection to a forwarding destination.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan ForwardingConnectTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the time without activity after which a connection ends.</summary>
	/// <value>
	/// <see langword="null"/>, the default, for no limit. Activity is the opening of a channel, data either way and a
	/// channel request that is sent or has a handler. Global requests and requests nobody handles are not, so keepalives
	/// hold nothing open. A connection does not end as idle while a server asks its approver about something of it, and an
	/// approval starts the limit again; neither keeps a connection without activity beyond this time plus one approval
	/// timeout.
	/// </value>
	public TimeSpan? ConnectionIdleTimeout { get; set; }

	/// <summary>Gets or sets the time without activity after which a channel ends.</summary>
	/// <value>
	/// <see langword="null"/>, the default, for no limit; activity is as for <see cref="ConnectionIdleTimeout"/>. The
	/// channel is closed; its connection stays.
	/// </value>
	public TimeSpan? ChannelIdleTimeout { get; set; }
}
