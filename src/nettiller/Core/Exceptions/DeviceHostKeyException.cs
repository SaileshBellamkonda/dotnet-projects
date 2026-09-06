// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The device host key was not trusted.
/// </summary>
/// <remarks>
/// <para>
/// Raised when host-key verification refuses the key of the device or of the jump host. Under strict verification (the default of the SSH package) that means the
/// SHA-256 fingerprint of the presented key does not match the fingerprint pinned for the endpoint in the host-key pins of the SSH options. A mismatch can
/// indicate a replaced device or an interception attempt, so a retry is not appropriate.
/// </para>
/// <para>
/// <see cref="HostKeyName"/> and <see cref="PresentedFingerprintSha256"/> describe the key the server presented, so an operator can compare it with the expected one.
/// Both are public information. The workflow steps report the failure as non-retriable.
/// </para>
/// </remarks>
public class DeviceHostKeyException : DeviceConnectionException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceHostKeyException"/> class.</summary>
	public DeviceHostKeyException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceHostKeyException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceHostKeyException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceHostKeyException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceHostKeyException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the algorithm name of the host key the server presented.</summary>
	/// <value>An algorithm name such as <c>ssh-ed25519</c>, or <see langword="null"/> when no key was received.</value>
	public string? HostKeyName { get; init; }

	/// <summary>Gets the SHA-256 fingerprint of the host key the server presented.</summary>
	/// <value>An unpadded base64 fingerprint, or <see langword="null"/> when no key was received. It is public information and safe to log.</value>
	public string? PresentedFingerprintSha256 { get; init; }
}
