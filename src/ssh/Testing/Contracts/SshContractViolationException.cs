// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing.Contracts;

/// <summary>The failure of a contract scenario: what was checked broke the rule.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshContractViolationException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="SshContractViolationException"/> class.</summary>
	public SshContractViolationException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshContractViolationException"/> class.</summary>
	/// <param name="message">What was observed.</param>
	public SshContractViolationException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshContractViolationException"/> class.</summary>
	/// <param name="message">What was observed.</param>
	/// <param name="innerException">What caused it.</param>
	public SshContractViolationException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	internal static void Require(bool condition, string message)
	{
		if (!condition)
		{
			throw new SshContractViolationException(message);
		}
	}
}
