// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>An allowed kind, with the namespace and the name that a call asks for.</summary>
internal sealed record KubernetesTarget
{
	public required string Group { get; init; }

	public required string Version { get; init; }

	public required string Kind { get; init; }

	public string? Namespace { get; init; }

	public string? Name { get; init; }

	public string ApiVersion => Group == "core" ? Version : $"{Group}/{Version}";

	// As the options write it
	public string GroupKind => $"{Group}/{Kind}";

	public string Root => Group == "core" ? $"api/{Version}" : $"apis/{Group}/{Version}";
}
