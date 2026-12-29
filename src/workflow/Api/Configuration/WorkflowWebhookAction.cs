// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// What a verified webhook delivery does.
/// </summary>
public enum WorkflowWebhookAction
{
	/// <summary>Starts an instance of the workflow of the hook.</summary>
	Start = 0,

	/// <summary>Raises an event on an instance that runs the workflow of the hook.</summary>
	RaiseEvent = 1,
}
