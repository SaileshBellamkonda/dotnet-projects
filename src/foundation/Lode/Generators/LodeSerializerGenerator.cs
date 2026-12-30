// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Generators;

/// <summary>
/// Source generator of Lode serializer metadata.
/// </summary>
/// <remarks>
/// <para>
/// It registers no output.
/// </para>
/// </remarks>
[Generator]
internal sealed class LodeSerializerGenerator : IIncrementalGenerator
{
	/// <inheritdoc/>
	public void Initialize(IncrementalGeneratorInitializationContext context)
	{
	}
}
