// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume;

/// <summary>
/// A session could not be resumed.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshResumeException : SshException
{
	/// <summary>Initializes a new instance of the <see cref="SshResumeException"/> class.</summary>
	public SshResumeException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshResumeException"/> class.</summary>
	/// <param name="message">The message.</param>
	public SshResumeException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshResumeException"/> class.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public SshResumeException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets why.</summary>
	/// <value>The reason.</value>
	public SshResumeFailure Failure { get; init; }
}
