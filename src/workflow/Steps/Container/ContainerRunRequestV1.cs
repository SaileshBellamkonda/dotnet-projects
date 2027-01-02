// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container;

/// <summary>A run of a container. Every value is kept in the workflow history, so put no secret in it.</summary>
public sealed record ContainerRunRequestV1 : BaseInput
{
	/// <summary>Gets the image with its tag or digest, as <c>AllowedImages</c> writes it.</summary>
	public required string Image { get; init; }

	/// <summary>Gets the name of the run: a repeat with the same key and request waits for the container that is still there.</summary>
	public required string Key { get; init; }

	/// <summary>Gets the arguments that replace the command of the image, or <see langword="null"/>.</summary>
	public IReadOnlyList<string>? Command { get; init; }

	/// <summary>Gets environment variables that hold no secret.</summary>
	public IReadOnlyDictionary<string, string>? Environment { get; init; }

	/// <summary>Gets how long the step waits; <see langword="null"/> takes <c>DefaultTimeout</c>.</summary>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets whether the logs are left out of the result.</summary>
	public bool OmitOutput { get; init; }
}
