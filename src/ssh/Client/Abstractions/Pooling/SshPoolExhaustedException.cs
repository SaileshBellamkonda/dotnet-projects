// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// No place in a pool came free in time.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshPoolExhaustedException : SshException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshPoolExhaustedException"/> class.
	/// </summary>
	public SshPoolExhaustedException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshPoolExhaustedException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshPoolExhaustedException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshPoolExhaustedException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshPoolExhaustedException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}
}
