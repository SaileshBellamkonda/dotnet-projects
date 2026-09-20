// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The settings of the SSH transport: how the identity of a device is verified, the jump host, the keep-alive, the authentication methods and the channel budget.
/// </summary>
/// <remarks>
/// <para>
/// The options are flat and bind from configuration under <c>NetTiller:Ssh</c> (<see cref="NetTillerSshBuilderExtensions.UseSshProtocol(INetTillerBuilder, string, bool)"/>); a credential domain (a keyed
/// <see cref="INetTillerBuilder"/>) has options of its own. They are validated when they are first used, and every problem is reported at once. The options of a credential domain that selected SSH are first used when the client of the domain is first
/// resolved, because the descriptor of the protocol carries <see cref="DefaultPort"/>; invalid options fail that resolution (and the start of the host, when the options are validated on start). The login itself (user name, password,
/// private key) comes from the resolved device credentials, not from these options.
/// </para>
/// <para>
/// <b>Port.</b> <see cref="DEFAULT_PORT"/> is the port of SSH, and <see cref="DefaultPort"/> overrides it by configuration for a credential domain. The port of a call is the port of the target, else <see cref="NetTillerOptions.Port"/>, else
/// <see cref="DefaultPort"/>, else <see cref="DEFAULT_PORT"/>; the core holds no port number and learns the default of the protocol from the descriptor that the SSH package registers.
/// </para>
/// <para>
/// <b>Host keys.</b> The default is <see cref="SshHostKeyVerificationMode.Strict"/>: every endpoint, and the jump host, needs an entry in <see cref="HostKeyFingerprints"/>. An entry is the
/// SHA-256 fingerprint of the host key as <c>ssh-keygen -lf</c> prints it, with or without the <c>SHA256:</c> prefix and the base64 padding. The key of an entry is <c>host:port</c> (the bracket
/// form <c>[ipv6]:port</c> for an IPv6 address), <c>host@port</c> (the form that survives configuration binding, where <c>:</c> separates the levels), or the bare host, which pins every
/// port. The most specific entry wins and is authoritative: when it exists and does not match, the key is refused.
/// </para>
/// <para>
/// <b>Key rotation.</b> The value of an entry may name several fingerprints separated by commas, semicolons or white space. Any of them matches, so a fleet can pin the old and the new key
/// of a device while the key is being replaced and drop the old one afterwards.
/// </para>
/// <para>
/// <b>Keep-alive.</b> <see cref="KeepAliveInterval"/> sends traffic that keeps firewall and address-translation state alive. It does not detect a dead peer (it needs no reply); a peer that goes
/// silent is detected by the read timeouts of the session. The probes a server sends itself (<c>ClientAliveInterval</c> of OpenSSH) are always answered, whatever this value is.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class SshOptions
{
	/// <summary>The default for <see cref="KeepAliveInterval"/>: 10 seconds.</summary>
	public static readonly TimeSpan DefaultKeepAliveInterval = TimeSpan.FromSeconds(10);

	/// <summary>The protocol key of SSH: <c>ssh</c>.</summary>
	/// <remarks>The package owns its key, as it owns its default port (<see cref="DEFAULT_PORT"/>): the SSH transport factory is named by it, and <c>UpdateSshProtocol</c> finds the selected protocol of the credential domain by it. The key of the descriptor of the protocol and the value of its telemetry tag are the same text.</remarks>
	public const string PROTOCOL_KEY = "ssh";

	/// <summary>The port of the SSH protocol: 22.</summary>
	/// <remarks>The default port of a device that is reached over SSH when neither the target, <see cref="NetTillerOptions.Port"/> nor <see cref="DefaultPort"/> names one. It is also the default for <see cref="SshJumpHostOptions.Port"/>.</remarks>
	public const int DEFAULT_PORT = 22;

	/// <summary>The default for <see cref="MaxConcurrentChannels"/>: 4.</summary>
	public const int DEFAULT_MAX_CONCURRENT_CHANNELS = 4;

	/// <summary>The most channels <see cref="MaxConcurrentChannels"/> may allow.</summary>
	public const int MAX_ALLOWED_CONCURRENT_CHANNELS = 100;

	/// <summary>Gets or sets the port that SSH devices are reached on when neither the target nor <see cref="NetTillerOptions.Port"/> names one.</summary>
	/// <value>A port from 1 to 65535, or <see langword="null"/> (the default) for <see cref="DEFAULT_PORT"/>.</value>
	/// <remarks>
	/// The override is read once, when the client of the credential domain is first resolved, and is not followed afterwards. The precedence of the sources is the port of the target, then <see cref="NetTillerOptions.Port"/>, then this value, then
	/// <see cref="DEFAULT_PORT"/>. Binds from <c>NetTiller:Ssh:DefaultPort</c>, or from the section of a keyed credential domain.
	/// </remarks>
	public int? DefaultPort { get; set; }

	/// <summary>Gets or sets how the host key of a device is verified.</summary>
	/// <value><see cref="SshHostKeyVerificationMode.Strict"/> by default.</value>
	public SshHostKeyVerificationMode HostKeyVerification { get; set; } = SshHostKeyVerificationMode.Strict;

	/// <summary>Gets the trusted SHA-256 host key fingerprints, keyed by endpoint.</summary>
	/// <value>A dictionary, empty by default; keys are compared ignoring case. See the remarks of the type for the key forms and for how several fingerprints are listed in one value.</value>
	public Dictionary<string, string> HostKeyFingerprints { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets the jump host (bastion) to tunnel through.</summary>
	/// <value>The jump host, or <see langword="null"/> for a direct connection.</value>
	public SshJumpHostOptions? JumpHost { get; set; }

	/// <summary>Gets or sets the interval of the traffic that keeps firewall and address-translation state alive.</summary>
	/// <value>A positive interval, or <see cref="TimeSpan.Zero"/> to disable it; 10 seconds by default.</value>
	public TimeSpan KeepAliveInterval { get; set; } = DefaultKeepAliveInterval;

	/// <summary>Gets or sets whether keyboard-interactive authentication may be attempted after the password.</summary>
	/// <value><see langword="true"/> by default.</value>
	/// <remarks>Only the first prompt of the exchange is answered with the password; a further prompt (a password change, a verification code) fails the attempt.</remarks>
	public bool AllowKeyboardInteractive { get; set; } = true;

	/// <summary>Gets or sets the number of channels the connection may have open at once, the interactive shell included.</summary>
	/// <value>From 1 to <see cref="MAX_ALLOWED_CONCURRENT_CHANNELS"/>; <see cref="DEFAULT_MAX_CONCURRENT_CHANNELS"/> by default (the shell, a file transfer and a forwarded port).</value>
	/// <remarks>
	/// A channel beyond the budget is refused at once with a <see cref="DeviceBusyException"/>. The SSH library would otherwise wait for a free channel without any timeout, and a server
	/// that allows fewer sessions than this value (<c>MaxSessions</c> of OpenSSH, 10 by default) refuses the channel itself, which is reported the same way.
	/// </remarks>
	public int MaxConcurrentChannels { get; set; } = DEFAULT_MAX_CONCURRENT_CHANNELS;

	/// <summary>Gets or sets a hook that adjusts the connection information of the SSH library before the connection is opened.</summary>
	/// <value>A callback, or <see langword="null"/>. It is not bound from configuration.</value>
	/// <remarks>
	/// <para>
	/// The hook runs last, after the transport applied the connection timeout, the encoding, the channel budget and the answers to server probes, so it can also undo them. It is the way to change the
	/// algorithms that are offered: the library offers modern algorithms first and keeps the legacy ones (Diffie-Hellman group 1 and group 14 with SHA-1, <c>ssh-rsa</c>, CBC ciphers,
	/// <c>hmac-sha1</c>) that classic network operating systems still require; remove the ones a fleet does not need, or add one the library does not offer by default.
	/// </para>
	/// <para>The hook must not block and must not keep the connection information after it returns.</para>
	/// </remarks>
	public Action<ConnectionInfo>? ConfigureConnectionInfo { get; set; }

	/// <summary>Gets or sets whether the transport answers the keep-alive probes a server sends on the shell channel.</summary>
	/// <value><see langword="true"/> by default. Tests set it to <see langword="false"/> to show what the answer is for; nothing else should.</value>
	/// <remarks>Not bound from configuration (it is not public).</remarks>
	internal bool AnswerServerProbes { get; set; } = true;
}
