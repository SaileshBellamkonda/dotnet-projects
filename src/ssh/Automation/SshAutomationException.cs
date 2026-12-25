// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Automation;

/// <summary>
/// A script failed.
/// </summary>
/// <remarks>
/// <para>
/// Neither the message nor the transcript holds a secret answer.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshAutomationException : SshException
{
	/// <summary>Initializes a new instance of the <see cref="SshAutomationException"/> class.</summary>
	public SshAutomationException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshAutomationException"/> class.</summary>
	/// <param name="message">The message.</param>
	public SshAutomationException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshAutomationException"/> class.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public SshAutomationException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets why.</summary>
	/// <value>The reason.</value>
	public SshAutomationFailure Failure { get; init; }

	/// <summary>Gets the step that failed.</summary>
	/// <value>Its index in the script, from zero.</value>
	public int StepIndex { get; init; }

	/// <summary>Gets what was received and sent up to the failure.</summary>
	/// <value>With control characters escaped.</value>
	public string Transcript { get; init; } = string.Empty;
}
