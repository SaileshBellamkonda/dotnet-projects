// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>A chat service from which an approval can be decided.</summary>
public enum WorkflowChatProvider
{
	/// <summary>Slack. A tenant is a workspace.</summary>
	Slack,

	/// <summary>Microsoft Teams. A tenant is a Microsoft Entra ID tenant.</summary>
	Teams,
}
