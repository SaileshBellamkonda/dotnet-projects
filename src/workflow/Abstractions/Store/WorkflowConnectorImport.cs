// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>What an import produced.</summary>
public sealed record WorkflowConnectorImport
{
	/// <summary>Gets the drafted connector document.</summary>
	/// <value>The text, or <see langword="null"/> when there are errors.</value>
	public string? Document { get; init; }

	/// <summary>Gets why there is no draft.</summary>
	/// <value>The errors; empty after a successful import.</value>
	public IReadOnlyList<string> Errors { get; init; } = [];

	/// <summary>Gets what was left out or changed.</summary>
	/// <value>The warnings.</value>
	public IReadOnlyList<string> Warnings { get; init; } = [];

	/// <summary>Gets how the connection has to authenticate.</summary>
	/// <value>Settings of the connection to set, without values.</value>
	public IReadOnlyList<string> AuthenticationHints { get; init; } = [];
}
