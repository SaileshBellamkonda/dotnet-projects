// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The metadata of a type that maps to one value.
/// </summary>
/// <typeparam name="T">The type.</typeparam>
/// <param name="read">Reads a value.</param>
/// <param name="write">Writes an object.</param>
internal sealed class ScalarTypeInfo<T>(ScalarReader<LodeNode, T> read, Func<T, LodeNode> write) : LodeTypeInfo<T>
{
	/// <inheritdoc/>
	internal override LodeNode Write(LodeNodeWriter writer, object value, int depth)
		=> write((T)value);

	/// <inheritdoc/>
	private protected override bool TryBindValue(LodeBinder binder, LodeNode node, out object? value)
	{
		if (read(node, out T? result))
		{
			value = result;
			return true;
		}

		value = null;
		return binder.DoesNotFit(node, Type);
	}
}
