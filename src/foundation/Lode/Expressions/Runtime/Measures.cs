// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Expressions.Runtime;

/// <summary>
/// The measures of the values of one evaluation.
/// </summary>
/// <remarks>
/// <para>
/// The measure of a map, list or tagged value is kept, so that each copy of a large value costs no walk.
/// </para>
/// </remarks>
internal sealed class Measures
{
	private readonly Dictionary<LodeNode, Measure> _known = new(ReferenceEqualityComparer.Instance);
	/// <summary>Measures a value, without recursion.</summary>
	/// <param name="value">A value without a part to evaluate.</param>
	/// <returns>Its measure.</returns>
	public Measure Of(LodeNode value)
	{
		if (!IsContainer(value))
		{
			return Scalar(value);
		}

		Stack<LodeNode> pending = new();
		pending.Push(value);
		while (pending.TryPeek(out LodeNode? next))
		{
			if (_known.ContainsKey(next))
			{
				pending.Pop();
				continue;
			}

			bool ready = true;
			foreach (LodeNode child in Children(next))
			{
				if (IsContainer(child) && !_known.ContainsKey(child))
				{
					pending.Push(child);
					ready = false;
				}
			}

			if (ready)
			{
				pending.Pop();
				_known[next] = Sum(next);
			}
		}

		return _known.GetValueOrDefault(value);
	}

	/// <summary>Gets the digits of an integer for a message, without writing out a huge one.</summary>
	/// <param name="value">The integer.</param>
	/// <returns>The text.</returns>
	public static string Digits(BigInteger value)
		=> value.GetBitLength() <= 256 ? value.ToString(CultureInfo.InvariantCulture) : "a large integer";

	private static bool IsContainer(LodeNode value)
		=> value is LodeMap or LodeList or LodeTagged { Payload: not null };

	private static IEnumerable<LodeNode> Children(LodeNode value)
		=> value switch
		{
			LodeMap map => map.Entries.Select(static entry => entry.Value),
			LodeList list => list.Items,
			_ => [((LodeTagged)value).Payload!], // A tagged value without a payload is no container.
		};

	private static Measure Scalar(LodeNode value)
	{
		long units = value switch
		{
			LodeString text => Encoding.UTF8.GetByteCount(text.Value),
			LodeBytes bytes => bytes.Value.Length,
			LodeInteger integer => integer.Value.GetBitLength() / 4,
			LodeNumber number => number.Text.Length,
			_ => 0,
		};
		return new(1, 0, units);
	}

	private Measure Sum(LodeNode container)
	{
		long values = 1;
		int levels = 0;
		long units = 0;
		foreach (LodeNode child in Children(container))
		{
			Measure measure = IsContainer(child) && _known.TryGetValue(child, out Measure known) ? known : Scalar(child);
			values = Add(values, measure.Values);
			levels = Math.Max(levels, measure.Levels);
			units = Add(units, Add(measure.Units, 1));
		}

		return new(values, levels + 1, units);
	}

	private static long Add(long total, long more)
		=> more > long.MaxValue - total ? long.MaxValue : total + more;
}
