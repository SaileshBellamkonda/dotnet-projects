// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// Extension methods on the workflow worker builder that register the compliance steps and workflows.
/// </summary>
public static class ComplianceWorkflowStepsWorkerBuilderExtensions
{
	/// <summary>Registers the compliance scan steps and workflows for a credential domain.</summary>
	/// <param name="builder">The workflow worker builder.</param>
	/// <param name="serviceKey">The key of the credential domain, or <see langword="null"/> (the default) for the domain without a key.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddNetTillerManagementComplianceSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		throw new NotImplementedException();
	}
}
