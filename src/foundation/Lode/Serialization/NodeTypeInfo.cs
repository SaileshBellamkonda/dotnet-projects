// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The metadata of <see cref="LodeNode"/>, which keeps any value, tags included.
/// </summary>
internal sealed class NodeTypeInfo : LodeTypeInfo<LodeNode>
{
	/// <inheritdoc/>
	internal override bool TryBind(LodeBinder binder, LodeNode node, out object? value)
	{
		value = node;
		return true;
	}

	/// <inheritdoc/>
	internal override LodeNode Write(LodeNodeWriter writer, object value, int depth)
		=> (LodeNode)value;
}
