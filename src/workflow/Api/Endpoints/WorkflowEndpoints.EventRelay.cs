// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Endpoints;

/// <content>The name of the built-in event relay, which no route starts, runs again or lists as a definition.</content>
internal static partial class WorkflowEndpoints
{
	/// <summary>Gets whether a name is the one reserved for the built-in event relay workflow.</summary>
	/// <remarks>
	/// Its input chooses the instance that receives an event, which the raise event route asks another permission for. So
	/// no caller of this API may choose that input: only trusted host code starts the relay, on a client of its own.
	/// </remarks>
	private static bool IsEventRelayName(string name)
		=> string.Equals(name, WorkflowConstants.WORKFLOW_EVENT_RELAY_NAME, StringComparison.Ordinal);
}
