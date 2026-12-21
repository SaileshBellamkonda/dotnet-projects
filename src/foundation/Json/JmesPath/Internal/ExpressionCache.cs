// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// The parsed expressions of one engine, at most <see cref="Capacity"/> of them; the least recently used one is evicted.
/// </summary>
/// <remarks>
/// <para>Safe for concurrent use. Only expressions that parsed are held, and nothing is parsed while the lock is held.</para>
/// </remarks>
internal sealed class ExpressionCache(int capacity)
{
	private readonly Lock _lock = new();
	private readonly Dictionary<string, LinkedListNode<KeyValuePair<string, JmesPathExpression>>> _entries = new(StringComparer.Ordinal);

	// The most recently used entry is first.
	private readonly LinkedList<KeyValuePair<string, JmesPathExpression>> _order = new();

	private long _hits;

	/// <summary>
	/// Gets the most expressions the cache holds.
	/// </summary>
	internal int Capacity { get; } = capacity;

	/// <summary>
	/// Gets the number of expressions held.
	/// </summary>
	internal int Count
	{
		get
		{
			lock (_lock)
			{
				return _entries.Count;
			}
		}
	}

	/// <summary>
	/// Gets the number of lookups that found an expression.
	/// </summary>
	internal long Hits
	{
		get
		{
			lock (_lock)
			{
				return _hits;
			}
		}
	}

	/// <summary>
	/// Looks up an expression and makes it the most recently used one.
	/// </summary>
	internal bool TryGet(string text, [NotNullWhen(true)] out JmesPathExpression? expression)
	{
		lock (_lock)
		{
			if (!_entries.TryGetValue(text, out LinkedListNode<KeyValuePair<string, JmesPathExpression>>? node))
			{
				expression = null;
				return false;
			}

			_hits++;
			MoveToFront(node);
			expression = node.Value.Value;
			return true;
		}
	}

	/// <summary>
	/// Adds an expression and returns the one the cache holds for the text, which is an earlier one when there is one.
	/// </summary>
	internal JmesPathExpression Add(string text, JmesPathExpression expression)
	{
		lock (_lock)
		{
			// Another thread may have parsed the same text in the meantime.
			if (_entries.TryGetValue(text, out LinkedListNode<KeyValuePair<string, JmesPathExpression>>? node))
			{
				MoveToFront(node);
				return node.Value.Value;
			}

			if (_entries.Count >= Capacity)
			{
				_entries.Remove(_order.Last!.Value.Key);
				_order.RemoveLast();
			}

			_entries.Add(text, _order.AddFirst(KeyValuePair.Create(text, expression)));
			return expression;
		}
	}

	private void MoveToFront(LinkedListNode<KeyValuePair<string, JmesPathExpression>> node)
	{
		_order.Remove(node);
		_order.AddFirst(node);
	}
}
