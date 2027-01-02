// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>A failure that another attempt cannot change.</summary>
internal static class KubernetesRefusal
{
	public static StepFailureException Of(string message) =>
		new(message, new FailureDetails(nameof(StepFailureException), message, isNonRetriable: true));
}
