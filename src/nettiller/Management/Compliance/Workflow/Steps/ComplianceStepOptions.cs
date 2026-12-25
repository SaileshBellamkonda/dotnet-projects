// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// What a host allows the compliance steps of one credential domain to do. Set it through the <c>configure</c> delegate
/// of <see cref="ComplianceWorkflowStepsWorkerBuilderExtensions.AddNetTillerManagementComplianceSteps"/>.
/// </summary>
public sealed class ComplianceStepOptions
{
	/// <summary>Gets or sets whether a scan result may hold the lines that made rules fail.</summary>
	/// <value><see langword="false"/> by default. A request still has to ask for the evidence.</value>
	/// <remarks>The lines are configuration text. They are redacted, and the workflow history keeps them.</remarks>
	public bool AllowEvidence { get; set; }
}
