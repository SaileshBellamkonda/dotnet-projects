// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH002 // The library applies strict key exchange itself; the mark is for its callers.

using System.Diagnostics.CodeAnalysis;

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

	/// <summary>Gets or sets what is told about debug messages of the peer.</summary>
	/// <value><see langword="null"/> drops them.</value>
	public Action<SshDebugMessage>? DebugListener { get; set; }

	/// <summary>Gets or sets a value indicating whether the listener also gets messages the peer does not ask to show.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool IncludeOptionalDebugMessages { get; set; }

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

		ValidateRole();
	}

	/// <summary>Checks what only one side has.</summary>
	private protected abstract void ValidateRole();
}
