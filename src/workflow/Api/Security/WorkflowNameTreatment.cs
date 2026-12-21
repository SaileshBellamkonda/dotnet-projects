// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// How a route handles workflow names for a caller that is restricted to some of them.
/// </summary>
/// <remarks>
/// A route without either value is refused to every restricted caller by the name gate, so a route added later cannot
/// leak instances by forgetting to say anything.
/// </remarks>
internal enum WorkflowNameTreatment
{
	/// <summary>The route handler applies the caller's name patterns itself.</summary>
	EnforcedByHandler,

	/// <summary>The route answers with no workflow or entity instance data, so every caller may use it.</summary>
	NoInstanceData,
}
