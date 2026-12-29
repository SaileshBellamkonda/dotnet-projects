// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Carriers.ProxyProtocol;

/// <summary>
/// A connection was refused because of its PROXY protocol header, or for want of one.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SshProxyProtocolCarrierLayer"/> throws it for every connection it closes. It carries nothing of what was
/// sent, so that an address a stranger claims does not reach a log.
/// </para>
/// <para>
/// Specification: the PROXY protocol, <see href="https://www.haproxy.org/download/1.8/doc/proxy-protocol.txt"/>
/// section 2.
/// </para>
/// </remarks>
public sealed class SshProxyProtocolException : SshCarrierException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshProxyProtocolException"/> class.
	/// </summary>
	public SshProxyProtocolException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshProxyProtocolException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the refusal.</param>
	public SshProxyProtocolException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshProxyProtocolException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the refusal.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshProxyProtocolException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets why the connection was refused.</summary>
	/// <value><see cref="SshProxyProtocolRefusal.Unspecified"/> when the thrower gave no reason.</value>
	public SshProxyProtocolRefusal Reason { get; init; }
}
