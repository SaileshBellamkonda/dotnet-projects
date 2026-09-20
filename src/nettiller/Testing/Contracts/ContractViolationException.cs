// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The failure of a contract scenario: the implementation under test did something its contract does not allow.
/// </summary>
/// <remarks>
/// The scenario sets assert through a small helper that throws this type instead of using the assertion library of a test framework, so that they can run in any framework and ship
/// in a package. The message names the clause that was violated and what was observed; it never contains device output beyond a short, escaped excerpt.
/// </remarks>
public sealed class ContractViolationException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="ContractViolationException"/> class.</summary>
	public ContractViolationException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContractViolationException"/> class.</summary>
	/// <param name="message">What the implementation did wrong.</param>
	public ContractViolationException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContractViolationException"/> class.</summary>
	/// <param name="message">What the implementation did wrong.</param>
	/// <param name="innerException">The failure that exposed it.</param>
	public ContractViolationException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
