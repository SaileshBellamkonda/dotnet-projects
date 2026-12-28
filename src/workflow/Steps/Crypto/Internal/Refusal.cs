// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto.Internal;

/// <summary>Makes the failures of the Crypto steps.</summary>
internal static class Refusal
{
	/// <summary>Makes a failure that carries a message only, so that no key or data reaches the history.</summary>
	/// <param name="message">What was refused, without a key, a secret reference or content of the input.</param>
	/// <returns>The <see cref="StepFailureException"/>.</returns>
	public static StepFailureException Because(string message) => new(message, (FailureDetails?)null);
}
