// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Represents what the test classes of one test project were seen to execute. Paths are relative to the workspace, with
/// forward slashes.
/// </summary>
internal sealed record CoverageMap
{
	public const int CURRENT_VERSION = 1;

	public required int Version { get; init; }

	// Every source and project file of the test project and of what it references, as it was when the map was built.
	public required IReadOnlyDictionary<string, CoverageInput> Inputs { get; init; }

	// Source file to the classes that executed a line of it.
	public required IReadOnlyDictionary<string, string[]> Files { get; init; }

	public required string[] Classes { get; init; }

	// The classes that may depend on more than the map can see, so they always run.
	public required string[] Opaque { get; init; }
}

/// <summary>
/// Represents one file as the map saw it.
/// </summary>
/// <param name="Hash">The hash of the content.</param>
/// <param name="Surface">The hash of the C# declarations without member bodies, or <see langword="null"/> when a change of the file cannot be narrowed.</param>
/// <param name="Hides">Whether the file can keep members that are declared in other files out of the coverage report.</param>
internal sealed record CoverageInput(string Hash, string? Surface, bool Hides = false);

/// <summary>
/// The JSON metadata of the map.
/// </summary>
[JsonSerializable(typeof(CoverageMap))]
internal sealed partial class CoverageJsonContext : JsonSerializerContext;
