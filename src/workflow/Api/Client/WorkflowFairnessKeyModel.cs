// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>The weight and running cap of one fairness key.</summary>
public sealed record WorkflowFairnessKeyModel
{
	/// <summary>Gets the fairness key, which has to be the one in the route.</summary>
	public required string Key { get; init; }

	/// <summary>Gets the weight, from 1 to 1000, or <see langword="null"/> for the default of the hub.</summary>
	public int? Weight { get; init; }

	/// <summary>Gets how many steps of the key may run at once, or <see langword="null"/> for the default of the hub.</summary>
	public int? MaxRunning { get; init; }
}
