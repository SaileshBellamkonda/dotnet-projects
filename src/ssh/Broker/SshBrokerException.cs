// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Broker;

/// <summary>
/// The broker or its endpoint could not be used.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshBrokerException : SshException
{
	/// <summary>Initializes a new instance of the <see cref="SshBrokerException"/> class.</summary>
	public SshBrokerException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshBrokerException"/> class.</summary>
	/// <param name="message">The message.</param>
	public SshBrokerException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshBrokerException"/> class.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public SshBrokerException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}
}
