// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>The fairness settings of a task hub.</summary>
public sealed record WorkflowFairnessSettingsModel
{
	/// <summary>Gets a value that indicates whether waiting steps are shared fairly between fairness keys.</summary>
	public bool Enabled { get; init; }

	/// <summary>Gets the weight of a key without its own, from 1, the default, to 1000.</summary>
	public int DefaultWeight { get; init; } = 1;

	/// <summary>Gets how many steps of one key may run at once unless the key says otherwise, or <see langword="null"/> for no cap.</summary>
	public int? DefaultMaxRunning { get; init; }
}
