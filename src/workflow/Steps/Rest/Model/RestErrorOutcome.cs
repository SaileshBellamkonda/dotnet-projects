// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Rest.Model;

/// <summary>The outcome of a mapped response status.</summary>
public enum RestErrorOutcome
{
	/// <summary>The step fails and is not retried.</summary>
	Fail,

	/// <summary>The step fails as a transient failure, which a retry policy may repeat.</summary>
	Retry,

	/// <summary>The step succeeds with an empty result.</summary>
	Empty,
}
