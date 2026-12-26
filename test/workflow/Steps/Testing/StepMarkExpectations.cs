// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Testing;

/// <summary>What a step library says about its own marks, for <see cref="StepMarkRules"/>.</summary>
/// <remarks>
/// A step or workflow is written as <c>Name@Version</c>, and a member of its input as <c>Name@Version:path</c>, where the path holds the camel
/// case names of the members, joined by a dot, with <c>[]</c> for an array item and <c>{}</c> for a dictionary value.
/// </remarks>
public sealed record StepMarkExpectations
{
	/// <summary>Gets the steps and workflows that are left unmarked on purpose.</summary>
	/// <value>Entries written as <c>Name@Version</c>. Their members are not looked at.</value>
	public IReadOnlyCollection<string> Unmarked { get; init; } = [];

	/// <summary>Gets the members whose name sounds like a secret but which hold none.</summary>
	/// <value>Entries written as <c>Name@Version:path</c>.</value>
	public IReadOnlyCollection<string> NotSecret { get; init; } = [];

	/// <summary>Gets the members the library expects to be marked as a connection name.</summary>
	/// <value>Entries written as <c>Name@Version:path</c>.</value>
	public IReadOnlyCollection<string> Connections { get; init; } = [];
}
