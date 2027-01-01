// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The metadata of a nullable value type.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="value">Gets the metadata of the value type.</param>
internal sealed class NullableTypeInfo<T>(Func<LodeTypeInfo<T>> value) : LodeTypeInfo<T?>
	where T : struct
{
	/// <inheritdoc/>
	internal override bool AcceptsNull => true;

	/// <inheritdoc/>
	internal override bool TryBind(LodeBinder binder, LodeNode node, out object? result)
		=> value().TryBind(binder, node, out result);

	/// <inheritdoc/>
	internal override LodeNode Write(LodeNodeWriter writer, object written, int depth)
		=> value().Write(writer, written, depth);
}
