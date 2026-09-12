// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Selects what the port-down orchestration does for a device's interfaces.
/// </summary>
/// <remarks>
/// Diagnosis and remediation are independent. <see cref="Diagnose"/> alone collects read-only evidence and changes
/// nothing. <see cref="Remediate"/> alone still classifies every interface's state but skips the diagnostic command
/// bundle. <see cref="DiagnoseAndRemediate"/> runs both; an interface that turns out to be up ends the same way either
/// choice would.
/// </remarks>
[Flags]
public enum PortDownActions
{
	/// <summary>Collect read-only evidence for every interface that is not up; change nothing.</summary>
	Diagnose = 1,

	/// <summary>Fix an interface that is down, subject to the guardrails on <see cref="PortDownInputV2"/>.</summary>
	Remediate = 2,

	/// <summary>Both <see cref="Diagnose"/> and <see cref="Remediate"/>.</summary>
	DiagnoseAndRemediate = Diagnose | Remediate,
}
