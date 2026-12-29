// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Carriers;

/// <summary>
/// A layer of a carrier could not be set up.
/// </summary>
/// <remarks>
/// <para>
/// A carrier that breaks after it was set up shows as a lost connection instead.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshCarrierException : SshException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshCarrierException"/> class.
	/// </summary>
	public SshCarrierException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshCarrierException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshCarrierException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshCarrierException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshCarrierException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the name of the layer that failed.</summary>
	/// <value>A short name the layer chooses, such as <c>tls</c>; empty when the thrower gave none.</value>
	public string Layer { get; init; } = string.Empty;
}
