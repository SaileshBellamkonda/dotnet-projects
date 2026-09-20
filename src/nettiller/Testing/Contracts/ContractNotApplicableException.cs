// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// Thrown by a contract scenario that cannot be exercised on the implementation at hand: the harness states, through its capability flags or through what it can offer, that the
/// behaviour the scenario checks does not exist for this implementation.
/// </summary>
/// <remarks>
/// A runner reports the scenario as skipped, with <see cref="Exception.Message"/> as the reason, and never as passed: a skipped scenario is a clause nobody checked. The adapter bases of the
/// test framework map this exception to a skip.
/// </remarks>
public sealed class ContractNotApplicableException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="ContractNotApplicableException"/> class.</summary>
	public ContractNotApplicableException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContractNotApplicableException"/> class.</summary>
	/// <param name="reason">Why the scenario does not apply.</param>
	public ContractNotApplicableException(string reason)
		: base(reason)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContractNotApplicableException"/> class.</summary>
	/// <param name="reason">Why the scenario does not apply.</param>
	/// <param name="innerException">The failure that showed it.</param>
	public ContractNotApplicableException(string reason, Exception innerException)
		: base(reason, innerException)
	{
	}
}
