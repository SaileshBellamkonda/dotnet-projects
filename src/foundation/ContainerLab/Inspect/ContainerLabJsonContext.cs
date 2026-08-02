// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Inspect;

/// <summary>
/// Provides JSON serialization context for ContainerLab inspect DTOs using System.Text.Json source generation.
/// </summary>
/// <remarks>
/// <para>
/// Mirrors <c>GoldBull.Http.HttpJsonGenerationContext</c>'s pattern for AOT-safety of this library's own code: every type a caller may deserialize
/// <c>containerlab inspect --format json</c> output into is registered here instead of relying on reflection-based serialization.
/// </para>
/// <para>
/// <see cref="List{T}"/> and <see cref="Dictionary{TKey, TValue}"/> wrappers of <see cref="ContainerLabNodeStatus"/> are both registered because the raw wire
/// shape of <c>inspect --format json</c> is unverified (see <see cref="ContainerLabInspectResult"/>) — whichever shape a real captured sample turns out to match,
/// its source-generated metadata is already available here.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabInspectResult"/>
/// <seealso cref="ContainerLabNodeStatus"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/source-generation">System.Text.Json source generation</seealso>
[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(ContainerLabNodeStatus))]
[JsonSerializable(typeof(List<ContainerLabNodeStatus>))]
[JsonSerializable(typeof(Dictionary<string, List<ContainerLabNodeStatus>>))]
[JsonSerializable(typeof(ContainerLabInspectResult))]
internal sealed partial class ContainerLabJsonContext : JsonSerializerContext
{
	/// <summary>Gets the singleton instance of the ContainerLab JSON generation context.</summary>
	public static readonly ContainerLabJsonContext Instance = new();
}
