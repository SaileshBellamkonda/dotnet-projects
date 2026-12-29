// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Makes the failure of a step whose request cannot be run. A message names paths and limits, never content.</summary>
internal static class Refusal
{
	public static StepFailureException Because(string message) => new(message, (FailureDetails?)null);

	public static StepFailureException TooLarge(long limit) => Because($"The content is larger than {limit} bytes.");
}
