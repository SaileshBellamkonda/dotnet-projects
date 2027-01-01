// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>Addresses of the workflow screens, relative to the application's base address, with every value encoded.</summary>
/// <param name="urls">The addresses of the registered screens, or <see langword="null"/> when the host has none.</param>
internal sealed class WorkflowLinks(WorkflowUiUrls? urls)
{
	public string? Instance(string hub, string instanceId, string? executionId) => urls?.ForHub(hub).Instance(instanceId, executionId);

	public string? Status(string hub, string status) => urls?.ForHub(hub).InstancesWithStatus(status);

	public string? Workers(string hub) => urls?.ForHub(hub).Workers;
}
