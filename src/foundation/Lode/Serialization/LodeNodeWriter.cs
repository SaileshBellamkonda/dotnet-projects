// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Turns objects into data, within the depth and value limits.
/// </summary>
/// <param name="mode">How the tags of polymorphic slots are written.</param>
/// <param name="limits">The limits.</param>
internal sealed class LodeNodeWriter(WriterMode mode, LodeLimits limits)
{
	private int _nodes;
	private int _newtypes;

	/// <summary>Gets how the tags of polymorphic slots are written.</summary>
	/// <value>The mode.</value>
	public WriterMode Mode => mode;

	/// <summary>Checks a level of the text, counted as the reader counts it: a map, a list or the payload of a tag.</summary>
	/// <param name="level">The level.</param>
	/// <exception cref="InvalidOperationException">Thrown when the level is below the depth limit.</exception>
	public void Enter(int level)
	{
		if (level > limits.MaxDepth)
		{
			throw new InvalidOperationException("The value nests deeper than a document may.");
		}
	}

	/// <summary>Enters a newtype, which adds no level to the text and so needs a bound of its own.</summary>
	/// <exception cref="InvalidOperationException">Thrown when newtypes wrap each other more often than the depth limit.</exception>
	public void EnterNewtype()
	{
		if (++_newtypes > limits.MaxDepth)
		{
			throw new InvalidOperationException("Newtypes wrap each other more deeply than a document may nest, or hold a cycle.");
		}
	}

	/// <summary>Leaves a newtype.</summary>
	public void LeaveNewtype()
		=> _newtypes--;

	/// <summary>Writes one value of a slot.</summary>
	/// <param name="info">The metadata of the declared type.</param>
	/// <param name="value">The object.</param>
	/// <param name="depth">The level the value stands on.</param>
	/// <returns>The data.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the value cannot be written.</exception>
	public LodeNode Write(LodeTypeInfo info, object? value, int depth)
	{
		if (++_nodes > limits.MaxNodes)
		{
			throw new InvalidOperationException("The value holds more values than a document may.");
		}

		if (value is null)
		{
			return new LodeNull();
		}

		// A cycle in the objects ends here.
		if (depth > limits.MaxDepth + 1L || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
		{
			throw new InvalidOperationException("The value nests deeper than a document may, or holds a cycle.");
		}

		return info.Write(this, value, depth);
	}
}
