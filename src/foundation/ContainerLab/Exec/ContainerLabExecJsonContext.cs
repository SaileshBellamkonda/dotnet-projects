// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Exec;

/// <summary>
/// Provides JSON serialization context for <c>containerlab exec --format json</c> DTOs using System.Text.Json
/// source generation.
/// </summary>
/// <remarks>
/// Mirrors <see cref="Inspect.ContainerLabJsonContext"/>'s pattern for AOT-safety of this library's own code:
/// a separate context scoped to the <c>Exec</c> folder's own DTO, kept apart from
/// <see cref="Inspect.ContainerLabJsonContext"/> since it models an entirely different <c>containerlab</c>
/// subcommand's wire shape.
/// </remarks>
/// <seealso cref="ContainerLabExecCommandResult"/>
/// <seealso cref="ContainerLabExecResultParser"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/source-generation">System.Text.Json source generation</seealso>
[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(ContainerLabExecCommandResult))]
[JsonSerializable(typeof(List<ContainerLabExecCommandResult>))]
[JsonSerializable(typeof(Dictionary<string, List<ContainerLabExecCommandResult>>))]
internal sealed partial class ContainerLabExecJsonContext : JsonSerializerContext
{
	/// <summary>Gets the singleton instance of the exec JSON generation context.</summary>
	public static readonly ContainerLabExecJsonContext Instance = new();
}
