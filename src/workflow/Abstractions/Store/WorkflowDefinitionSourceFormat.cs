// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>The format of the text a workflow definition was published from.</summary>
public enum WorkflowDefinitionSourceFormat
{
	/// <summary>A JSON document.</summary>
	Json = 0,

	/// <summary>A Lode document.</summary>
	Lode = 1,
}
