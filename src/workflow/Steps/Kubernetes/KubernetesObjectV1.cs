// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>One object as it was read.</summary>
public sealed record KubernetesObjectV1 : BaseResult
{
	/// <summary>Gets which object it is.</summary>
	public required KubernetesObjectReferenceV1 Reference { get; init; }

	/// <summary>Gets the object as JSON when it was asked for. A <c>Secret</c> is never returned this way.</summary>
	public string? Json { get; init; }

	/// <summary>Gets the key names of a <c>Secret</c>, never the values.</summary>
	public IReadOnlyList<string>? SecretKeys { get; init; }
}
