// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// Projections: <c>[*]</c>, <c>*</c>, slices, filters and flatten.
/// </content>
internal sealed partial class Evaluator
{
	private Value Project(ProjectionNode projection, Value current, Scope? scope)
		=> projection.Kind switch
		{
			ProjectionKind.Slice => Slice(projection, current, scope),
			ProjectionKind.Values => current.Kind is ValueKind.Object
				? Collect(projection, Entries(current).Values, scope)
				: Value.Null,
			_ when current.Kind is not ValueKind.Array => Value.Null,
			ProjectionKind.Flatten => Collect(projection, Flatten(current), scope),
			_ => Collect(projection, Items(current), scope),
		};

	/// <summary>
	/// Applies a projection to its items and keeps the results that are not <c>null</c>.
	/// </summary>
	private Value Collect(ProjectionNode projection, IEnumerable<Value> items, Scope? scope)
	{
		List<Value> results = [];
		foreach (Value item in items)
		{
			if (projection.Condition is not null && !IsTruthy(Evaluate(projection.Condition, item, scope)))
			{
				continue;
			}

			Value result = Apply(projection.Each, item, scope);
			if (!result.IsNull)
			{
				results.Add(result);
			}
		}

		Charge(results.Count);
		return Value.Array([.. results]);
	}

	/// <summary>
	/// Applies the right side of a projection to one item.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The right side is the current node, or a sequence that starts with it. Its second step reads the item itself, so it runs
	/// on a <c>null</c> item too; only a multiselect there follows a dot and gives <c>null</c> for <c>null</c>.
	/// </para>
	/// </remarks>
	private Value Apply(SyntaxNode each, Value item, Scope? scope)
	{
		Charge(1);
		if (each is not SequenceNode sequence)
		{
			return item;
		}

		SyntaxNode step = sequence.Steps[1];
		return item.IsNull && step is MultiSelectListNode or MultiSelectHashNode
			? Value.Null
			: Follow(sequence.Steps, 2, Evaluate(step, item, scope), scope);
	}

	private List<Value> Flatten(Value array)
	{
		List<Value> items = [];
		foreach (Value item in Items(array))
		{
			if (item.Kind is ValueKind.Array)
			{
				items.AddRange(Items(item));
			}
			else
			{
				items.Add(item);
			}
		}

		return items;
	}

	private Value Slice(ProjectionNode projection, Value current, Scope? scope)
	{
		SliceBounds bounds = projection.Bounds!.Value;
		int step = bounds.Step ?? 1;
		if (step == 0)
		{
			throw JmesPathErrors.InvalidValue("The step of a slice must not be zero.");
		}

		if (current.Kind is ValueKind.Array)
		{
			Value[] items = Items(current);
			List<Value> taken = [.. Positions(bounds, step, items.Length).Select(position => items[position])];
			return Collect(projection, taken, scope);
		}

		if (current.Kind is not ValueKind.String)
		{
			return Value.Null;
		}

		// A slice of a string counts code points and gives a string, which the rest applies to as a whole.
		int[] codePoints = CodePoints.Of(Text(current));
		string sliced = CodePoints.ToText([.. Positions(bounds, step, codePoints.Length).Select(position => codePoints[position])]);
		Charge(sliced.Length);
		return Apply(projection.Each, Value.String(sliced), scope);
	}

	private static IEnumerable<int> Positions(SliceBounds bounds, int step, int count)
	{
		// Arithmetic in long, so that a bound or a step at the edge of int cannot wrap around.
		long start = bounds.Start is { } first ? Bound(first, step, count) : step > 0 ? 0 : count - 1;
		long stop = bounds.Stop is { } last ? Bound(last, step, count) : step > 0 ? count : -1;
		for (long position = start; step > 0 ? position < stop : position > stop; position += step)
		{
			yield return (int)position;
		}

		static long Bound(long bound, int step, int count)
		{
			if (bound < 0)
			{
				bound += count;
				return bound >= 0 ? bound : step < 0 ? -1 : 0;
			}

			return bound < count ? bound : step < 0 ? count - 1 : count;
		}
	}
}
