// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// Records which opt-in planes a host mapped, so that discovery reports what is really reachable.
/// </summary>
/// <remarks>
/// Set by the mapping call itself rather than read from <see cref="WorkflowApiOptions.EnableAdmin"/>, which a host
/// reads to decide and may overrule either way.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection, so it is not actually unused.")]
internal sealed class WorkflowApiPlanes
{
	/// <summary>Gets or sets a value indicating whether the admin plane is mapped.</summary>
	public bool AdminMapped { get; set; }

	/// <summary>Gets or sets a value indicating whether the approval routes are mapped.</summary>
	public bool ApprovalsMapped { get; set; }

	/// <summary>Gets or sets a value indicating whether the schedule routes are mapped.</summary>
	public bool SchedulesMapped { get; set; }

	/// <summary>Gets or sets a value indicating whether the limit routes are mapped.</summary>
	public bool LimitsMapped { get; set; }

	/// <summary>Gets or sets a value indicating whether the connector routes are mapped.</summary>
	public bool ConnectorsMapped { get; set; }
}
