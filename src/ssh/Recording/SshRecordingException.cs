// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// The error of a recording that cannot be written or read.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshRecordingException : SshException
{
	/// <summary>Initializes a new instance of the <see cref="SshRecordingException"/> class.</summary>
	public SshRecordingException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshRecordingException"/> class with a message.</summary>
	/// <param name="message">What went wrong.</param>
	public SshRecordingException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshRecordingException"/> class with a message and a cause.</summary>
	/// <param name="message">What went wrong.</param>
	/// <param name="innerException">The cause.</param>
	public SshRecordingException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets what went wrong.</summary>
	/// <value><see cref="SshRecordingFault.Storage"/> unless set.</value>
	public SshRecordingFault Fault { get; init; }

	/// <summary>Gets the part in which reading stopped.</summary>
	/// <value>Starts at 1; 0 when the fault is not about reading a part.</value>
	public int Part { get; init; }

	/// <summary>Gets the first broken position.</summary>
	/// <value>
	/// The offset in the part, in bytes, of the first frame or header that cannot be verified; 0 when the fault is not
	/// about reading a part.
	/// </value>
	public long Position { get; init; }
}
