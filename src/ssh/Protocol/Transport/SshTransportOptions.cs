// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH002 // The library applies strict key exchange itself; the mark is for its callers.
#pragma warning disable GBSSH010 // The transport applies the hooks; the mark is for those who implement them.

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// What one side of a transport is set up with. Use the client or the server options.
/// </summary>
/// <remarks>
/// <para>
/// The values are read when a connection is set up.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 4 to 11.
/// </para>
/// </remarks>
public abstract class SshTransportOptions
{
	private protected SshTransportOptions()
	{
	}

	/// <summary>Gets or sets the algorithms of this side.</summary>
	/// <value>Required.</value>
	public required ISshRegistry Registry { get; set; }

	/// <summary>Gets or sets the bounds put on the peer.</summary>
	/// <value>The defaults of <see cref="SshLimits"/>.</value>
	public SshLimits Limits { get; set; } = new();

	/// <summary>Gets or sets the identification to send.</summary>
	/// <value><see langword="null"/> sends the library's.</value>
	public SshIdentification? Identification { get; set; }

	/// <summary>Gets or sets the random source.</summary>
	/// <value><see langword="null"/> uses the library's.</value>
	public ISshRandom? Random { get; set; }

	/// <summary>Gets or sets the clock of the time limits.</summary>
	/// <value>
	/// The system clock by default. It measures <see cref="SshLimits.HandshakeTimeout"/>,
	/// <see cref="SshLimits.ReExchangeInterval"/>, <see cref="SshLimits.ReExchangeTimeout"/> and
	/// <see cref="SshLimits.MaximumPeerReExchangesPerMinute"/>, also once a connection runs on the transport. Whoever runs
	/// user authentication measures <see cref="SshLimits.AuthenticationTimeout"/> with it.
	/// </value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets a value indicating whether strict key exchange is offered.</summary>
	/// <value><see langword="true"/> by default.</value>
	[Experimental("GBSSH002", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/strict-key-exchange.html")]
	public bool StrictKeyExchange { get; set; } = true;

	/// <summary>Gets or sets a value indicating whether extension negotiation is offered in the first key exchange.</summary>
	/// <value><see langword="true"/> by default; without it the peer's EXT_INFO is a protocol error.</value>
	public bool ExtensionNegotiation { get; set; } = true;

	/// <summary>Gets or sets the extensions this side sends.</summary>
	/// <value>None by default.</value>
	public IReadOnlyList<ISshExtension> Extensions { get; set; } = [];

	/// <summary>Gets or sets a value indicating whether packets get extra padding in varying amounts.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool TrafficPadding { get; set; }

	/// <summary>Gets or sets what the transport writes its log to.</summary>
	/// <value>
	/// <see langword="null"/>, the default, logs nothing. No entry holds a key, a password or a payload.
	/// </value>
	public ILogger? Logger { get; set; }

	/// <summary>Gets or sets what filters the text of the peer before it is logged, applied in order.</summary>
	/// <value>None by default, so the text is logged cut and escaped. A debug message's log text is filtered too.</value>
	public IReadOnlyList<ISshPeerTextFilter> PeerTextFilters { get; set; } = [];

	/// <summary>Gets or sets what is told of each key exchange that completed, the first included, to count them.</summary>
	/// <value>
	/// <see langword="null"/>, the default, for nothing. It gets the algorithms in effect from then on. It is called while
	/// the connection is read, so it returns quickly and does not throw.
	/// </value>
	public Action<SshNegotiatedAlgorithms>? KeyExchangeListener { get; set; }

	/// <summary>Gets or sets what is told when the connection ends while its keys are being exchanged again.</summary>
	/// <value>
	/// <see langword="null"/>, the default, for nothing. It gets what ended the connection; a first key exchange that
	/// fails is not reported here, as the call that makes the connection throws. It is called while the connection ends,
	/// so it returns quickly and does not throw.
	/// </value>
	public Action<SshDisconnectedException>? ReExchangeFailureListener { get; set; }

	/// <summary>Gets or sets what is told about debug messages of the peer.</summary>
	/// <value><see langword="null"/> drops them.</value>
	public Action<SshDebugMessage>? DebugListener { get; set; }

	/// <summary>Gets or sets a value indicating whether the listener also gets messages the peer does not ask to show.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool IncludeOptionalDebugMessages { get; set; }

	// RFC 4253 section 6.1: every implementation takes a packet of this size.
	// Gap TRN-G5.
	private const int SMALLEST_PACKET_MAXIMUM = 35000;

	/// <summary>Checks the options.</summary>
	/// <exception cref="ArgumentException">Thrown when a value cannot be used.</exception>
	public void Validate()
	{
		if (Registry is null || Limits is null || TimeProvider is null || Extensions is null)
		{
			throw new ArgumentException("The registry, the limits, the clock and the extensions are required.");
		}

		if (!StrictKeyExchange && Registry.Ciphers.Any(static cipher => cipher.RequiresStrictKeyExchange))
		{
			throw new ArgumentException("A cipher of the registry is safe only with strict key exchange, which is turned off.");
		}

		// Which of two would decide is not something to guess.
		if (Extensions.OfType<ISshIdentificationExtension>().Skip(1).Any() || Extensions.OfType<ISshAlgorithmPreference>().Skip(1).Any())
		{
			throw new ArgumentException("A connection takes one identification extension and one algorithm preference.");
		}

		ValidateLimits(Limits);
		ValidateRole();
	}

	// The limits of the transport; a value that would refuse everything or that no timer takes is a mistake.
	private static void ValidateLimits(SshLimits limits)
	{
		bool usable = limits.MaximumPacketLength >= SMALLEST_PACKET_MAXIMUM
			&& limits.MaximumIdentificationLines >= 0
			&& limits.MaximumIdentificationLineLength > 0
			&& limits.MaximumIgnoredMessagesBeforeAuthentication >= 0
			&& limits.MaximumHandshakeMemory > 0
			&& limits.MaximumPeerReExchangesPerMinute >= 0
			&& limits.MaximumQueuedBytes > 0
			&& limits.ReExchangeDataLimit > 0
			// Gap TRN-G37.
			&& IsUsable(limits.HandshakeTimeout)
			&& IsUsable(limits.ReExchangeInterval)
			&& IsUsable(limits.ReExchangeTimeout);

		if (!usable)
		{
			throw new ArgumentException("A limit is out of range: counts and sizes are positive, a packet maximum is at least 35000.");
		}
	}

	// A timer takes up to this many milliseconds.
	private static bool IsUsable(TimeSpan time) =>
		time == Timeout.InfiniteTimeSpan || (time > TimeSpan.Zero && time.TotalMilliseconds <= uint.MaxValue - 1);

	/// <summary>Checks what only one side has.</summary>
	private protected abstract void ValidateRole();
}
