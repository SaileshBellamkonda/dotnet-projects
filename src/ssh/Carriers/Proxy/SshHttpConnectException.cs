// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>
/// An HTTP proxy did not open the tunnel.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9110 sections 9.3.6 and 15.5.8.
/// </para>
/// </remarks>
public class SshHttpConnectException : SshCarrierException
{
	/// <summary>Initializes a new instance of the <see cref="SshHttpConnectException"/> class.</summary>
	public SshHttpConnectException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshHttpConnectException"/> class with a message.</summary>
	/// <param name="message">What failed.</param>
	public SshHttpConnectException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshHttpConnectException"/> class with a message and a cause.</summary>
	/// <param name="message">What failed.</param>
	/// <param name="innerException">The cause.</param>
	public SshHttpConnectException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the status the proxy answered with.</summary>
	/// <value>407 when it asks for authentication; <see langword="null"/> when there was no readable answer.</value>
	public int? StatusCode { get; init; }
}
