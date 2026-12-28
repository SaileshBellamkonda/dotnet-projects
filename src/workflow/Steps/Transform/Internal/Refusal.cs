// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform.Internal;

/// <summary>Makes the failures of the Transform steps.</summary>
internal static class Refusal
{
	/// <summary>Makes a failure that carries a message only, so that no content of a source reaches the history.</summary>
	/// <param name="message">What was refused, without content of the data.</param>
	/// <returns>The <see cref="StepFailureException"/>.</returns>
	public static StepFailureException Because(string message) => new(message, (FailureDetails?)null);

	/// <summary>Makes the failure of an expression that cannot be parsed or evaluated.</summary>
	/// <param name="exception">What the engine threw. Its message can quote the data, so it is not kept.</param>
	/// <returns>The <see cref="StepFailureException"/>.</returns>
	public static StepFailureException Unusable(JmesPathException exception)
		=> Because($"The JMESPath expression cannot be used ({exception.ErrorType}).");
}
