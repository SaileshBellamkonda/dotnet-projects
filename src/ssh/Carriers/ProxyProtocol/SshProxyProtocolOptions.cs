// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Carriers.ProxyProtocol;

/// <summary>
/// Settings of reading the PROXY protocol header that a relay sends.
/// </summary>
/// <remarks>
/// <para>
/// A server whose layer is made from settings that cannot be used does not start: the start fails with
/// <c>OptionsValidationException</c>.
/// </para>
/// <para>
/// Specification: the PROXY protocol, <see href="https://www.haproxy.org/download/1.8/doc/proxy-protocol.txt"/>
/// section 2.
/// </para>
/// </remarks>
public sealed class SshProxyProtocolOptions
{
	/// <summary>Gets the networks of the relays whose header is believed.</summary>
	/// <value>Empty at first. At least one is needed, and a connection from any other address is closed.</value>
	public IList<IPNetwork> TrustedRelays { get; } = [];

	/// <summary>Gets or sets how long the whole header is waited for.</summary>
	/// <value>5 seconds by default, and never below 3 seconds.</value>
	public TimeSpan HeaderTimeout { get; set; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets or sets the longest length that a version 2 header may state.</summary>
	/// <value>4096 octets by default.</value>
	// Gap FWD-G8.
	public int MaximumHeaderLength { get; set; } = 4096;

	/// <summary>Gets or sets the clock of the time limit.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;
}
