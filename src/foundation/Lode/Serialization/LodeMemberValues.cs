// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The values that a document gave for the members of a type, by the index of the member.
/// </summary>
/// <remarks>
/// <para>
/// Supports the code that the source generator emits. It is not for direct use.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class LodeMemberValues
{
	private readonly object?[] _values;
	private readonly bool[] _present;

	internal LodeMemberValues(int count)
	{
		_values = new object?[count];
		_present = new bool[count];
	}

	/// <summary>Says whether a member has a value.</summary>
	/// <param name="index">The index of the member.</param>
	/// <returns><see langword="false"/> when the default of the member applies.</returns>
	public bool Has(int index)
		=> _present[index];

	/// <summary>Gets the value of a member.</summary>
	/// <typeparam name="TValue">The type of the member.</typeparam>
	/// <param name="index">The index of the member.</param>
	/// <returns>The value; <see langword="default"/> without one.</returns>
	public TValue Get<TValue>(int index)
		// Without a value the generated code gets the default of the member type, null included.
		=> _values[index] is TValue value ? value : default!;

	internal void Set(int index, object? value)
	{
		_values[index] = value;
		_present[index] = true;
	}
}
