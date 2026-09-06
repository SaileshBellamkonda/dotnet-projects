// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// The key of the row that a node belongs to, carried down the walk so that a change can name it; the text is only built when a change is reported.
/// </summary>
/// <param name="Entry">The key entry that selected the list of the row; <see langword="null"/> outside a keyed row.</param>
/// <param name="Row">The row.</param>
internal readonly record struct KeyedRow(KeyEntry? Entry, JsonNode? Row);

/// <summary>
/// The walk of <see cref="StructuredDiff"/> over two documents that are already pruned: it pairs nodes, reports what differs, and builds the RFC 6902 operations as it goes.
/// </summary>
internal sealed class DiffEngine : IDisposable
{
	/// <summary>The index token of RFC 6902 that appends to a list: used for an addition to a list compared by key or as unordered when the rows or elements that matched changed their relative order, since then the index of the addition in the new list is not an index in the patched list.</summary>
	private const string APPEND_TOKEN = "-";

	/// <summary>The partner of a row or element of the new list that has no partner in the old list.</summary>
	private const int NO_PARTNER = -1;

	private readonly ResolvedOptions _options;
	private readonly CanonicalWriter _canonical;
	private readonly List<StructuredChange> _changes = [];
	private readonly List<PatchOperation> _operations = [];
	private int _added;
	private int _removed;
	private int _changed;
	private bool _truncated;
	private bool _disposed;

	/// <summary>Initializes an engine for one comparison.</summary>
	/// <param name="options">The resolved options.</param>
	public DiffEngine(ResolvedOptions options)
	{
		_options = options;
		_canonical = new CanonicalWriter(options);
	}

	/// <summary>Compares two documents.</summary>
	/// <param name="oldDocument">The old, pruned document.</param>
	/// <param name="newDocument">The new, pruned document.</param>
	/// <returns>The result.</returns>
	public StructuredDiffResult Run(JsonNode? oldDocument, JsonNode? newDocument)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		CompareNodes(oldDocument, newDocument, PathNode.Root, PathNode.Root, default);
		return new StructuredDiffResult(_changes.AsReadOnly(), _operations.AsReadOnly(), _truncated, _added, _removed, _changed);
	}

	/// <summary>Releases the writer.</summary>
	public void Dispose()
	{
		_disposed = true;
		_canonical.Dispose();
	}

	private void CompareNodes(JsonNode? oldNode, JsonNode? newNode, PathNode oldPath, PathNode newPath, KeyedRow row)
	{
		RuntimeHelpers.EnsureSufficientExecutionStack();
		NodeKind kind = JsonScalar.KindOf(oldNode);
		if (kind != JsonScalar.KindOf(newNode))
		{
			EmitChanged(oldNode, newNode, oldPath, newPath, row);
			return;
		}

		switch (kind)
		{
			case NodeKind.Null:
			case NodeKind.True:
			case NodeKind.False:
				return;
			case NodeKind.Number:
				if (!NumberCanonicalizer.AreEqual(JsonScalar.GetNumberText(oldNode!), JsonScalar.GetNumberText(newNode!)))
				{
					EmitChanged(oldNode, newNode, oldPath, newPath, row);
				}

				return;
			case NodeKind.String:
				if (!string.Equals(JsonScalar.GetString(oldNode!), JsonScalar.GetString(newNode!), StringComparison.Ordinal))
				{
					EmitChanged(oldNode, newNode, oldPath, newPath, row);
				}

				return;
			default:
				break;
		}

		if (newPath.Depth >= _options.MaxDepth)
		{
			if (!string.Equals(_canonical.ToText(oldNode, oldPath), _canonical.ToText(newNode, newPath), StringComparison.Ordinal))
			{
				EmitChanged(oldNode, newNode, oldPath, newPath, row);
			}

			return;
		}

		if (kind == NodeKind.Object)
		{
			CompareObjects(oldNode!.AsObject(), newNode!.AsObject(), oldPath, newPath, row);
		}
		else
		{
			CompareLists(oldNode!.AsArray(), newNode!.AsArray(), oldPath, newPath, row);
		}
	}

	private void CompareObjects(JsonObject oldObject, JsonObject newObject, PathNode oldPath, PathNode newPath, KeyedRow row)
	{
		// The member sets are built here, ordinal, instead of looking a name up in the other object: an object that was parsed case-insensitively would match "A" to "a".
		Dictionary<string, JsonNode?> oldMembers = new(StringComparer.Ordinal);
		foreach (KeyValuePair<string, JsonNode?> member in oldObject)
		{
			oldMembers[member.Key] = member.Value;
		}

		foreach (KeyValuePair<string, JsonNode?> member in newObject)
		{
			if (_truncated)
			{
				return;
			}

			PathNode oldChild = oldPath.Child(member.Key);
			PathNode newChild = newPath.Child(member.Key);
			if (oldMembers.Remove(member.Key, out JsonNode? oldValue))
			{
				CompareNodes(oldValue, member.Value, oldChild, newChild, row);
			}
			else
			{
				EmitAdded(member.Value, newChild, oldChild, row, null);
			}
		}

		foreach (KeyValuePair<string, JsonNode?> member in oldObject)
		{
			if (_truncated)
			{
				return;
			}

			if (oldMembers.ContainsKey(member.Key))
			{
				EmitRemoved(member.Value, oldPath.Child(member.Key), row, null);
			}
		}
	}

	private void CompareLists(JsonArray oldList, JsonArray newList, PathNode oldPath, PathNode newPath, KeyedRow row)
	{
		KeyEntry? entry = _options.FindKeyEntry(newPath, oldPath);
		if (entry is not null)
		{
			CompareKeyedLists(oldList, newList, oldPath, newPath, entry, row);
		}
		else if (_options.ListMode == StructuredListMode.Unordered)
		{
			CompareUnorderedLists(oldList, newList, oldPath, newPath, row);
		}
		else
		{
			ComparePositionalLists(oldList, newList, oldPath, newPath, row);
		}
	}

	private void ComparePositionalLists(JsonArray oldList, JsonArray newList, PathNode oldPath, PathNode newPath, KeyedRow row)
	{
		int common = Math.Min(oldList.Count, newList.Count);
		for (int i = 0; i < common; i++)
		{
			if (_truncated)
			{
				return;
			}

			CompareNodes(oldList[i], newList[i], oldPath.Child(i), newPath.Child(i), row);
		}

		if (oldList.Count == newList.Count)
		{
			return;
		}

		List<PatchOperation> removals = [];
		List<PatchOperation> additions = [];
		for (int i = common; i < oldList.Count; i++)
		{
			EmitRemoved(oldList[i], oldPath.Child(i), row, removals);
		}

		for (int i = common; i < newList.Count; i++)
		{
			EmitAdded(newList[i], newPath.Child(i), oldPath.Child(i), row, additions);
		}

		Flush(removals, additions);
	}

	private void CompareUnorderedLists(JsonArray oldList, JsonArray newList, PathNode oldPath, PathNode newPath, KeyedRow row)
	{
		Dictionary<string, Queue<int>> available = new(StringComparer.Ordinal);
		for (int i = 0; i < oldList.Count; i++)
		{
			string text = _canonical.ToText(oldList[i], oldPath.Child(i));
			if (!available.TryGetValue(text, out Queue<int>? queue))
			{
				queue = new Queue<int>();
				available.Add(text, queue);
			}

			queue.Enqueue(i);
		}

		bool[] matched = new bool[oldList.Count];
		int[] partners = new int[newList.Count];
		for (int j = 0; j < partners.Length; j++)
		{
			partners[j] = NO_PARTNER;
			if (available.TryGetValue(_canonical.ToText(newList[j], newPath.Child(j)), out Queue<int>? queue) && queue.Count > 0)
			{
				partners[j] = queue.Dequeue();
				matched[partners[j]] = true;
			}
		}

		bool keepsOrder = KeepsOrder(partners);
		List<PatchOperation> removals = [];
		List<PatchOperation> additions = [];
		for (int j = 0; j < partners.Length; j++)
		{
			if (_truncated)
			{
				return;
			}

			if (partners[j] == NO_PARTNER)
			{
				EmitAdded(newList[j], newPath.Child(j), AdditionPath(oldPath, j, keepsOrder), row, additions);
			}
		}

		for (int i = 0; i < oldList.Count; i++)
		{
			if (_truncated)
			{
				return;
			}

			if (!matched[i])
			{
				EmitRemoved(oldList[i], oldPath.Child(i), row, removals);
			}
		}

		Flush(removals, additions);
	}

	private void CompareKeyedLists(JsonArray oldList, JsonArray newList, PathNode oldPath, PathNode newPath, KeyEntry entry, KeyedRow outer)
	{
		Dictionary<string, Queue<int>> oldByKey = new(StringComparer.Ordinal);
		List<int> oldUnkeyed = [];
		for (int i = 0; i < oldList.Count; i++)
		{
			if (!CanonicalWriter.TryGetKey(oldList[i], entry, out string key))
			{
				oldUnkeyed.Add(i);
				continue;
			}

			if (!oldByKey.TryGetValue(key, out Queue<int>? queue))
			{
				queue = new Queue<int>();
				oldByKey.Add(key, queue);
			}

			queue.Enqueue(i);
		}

		bool[] matched = new bool[oldList.Count];
		bool[] keyed = new bool[newList.Count];
		int[] partners = new int[newList.Count];
		int unkeyedPaired = 0;
		for (int j = 0; j < partners.Length; j++)
		{
			partners[j] = NO_PARTNER;
			keyed[j] = CanonicalWriter.TryGetKey(newList[j], entry, out string newKey);
			if (keyed[j])
			{
				if (oldByKey.TryGetValue(newKey, out Queue<int>? queue) && queue.Count > 0)
				{
					partners[j] = queue.Dequeue();
				}
			}
			else if (unkeyedPaired < oldUnkeyed.Count)
			{
				partners[j] = oldUnkeyed[unkeyedPaired++];
			}

			if (partners[j] != NO_PARTNER)
			{
				matched[partners[j]] = true;
			}
		}

		bool keepsOrder = KeepsOrder(partners);
		List<PatchOperation> removals = [];
		List<PatchOperation> additions = [];
		for (int j = 0; j < partners.Length; j++)
		{
			if (_truncated)
			{
				return;
			}

			JsonNode? newRow = newList[j];
			KeyedRow rowKey = keyed[j] ? new KeyedRow(entry, newRow) : outer;
			if (partners[j] == NO_PARTNER)
			{
				EmitAdded(newRow, newPath.Child(j), AdditionPath(oldPath, j, keepsOrder), rowKey, additions);
			}
			else
			{
				CompareNodes(oldList[partners[j]], newRow, oldPath.Child(partners[j]), newPath.Child(j), rowKey);
			}
		}

		for (int i = 0; i < oldList.Count; i++)
		{
			if (_truncated)
			{
				return;
			}

			if (!matched[i])
			{
				KeyedRow rowKey = CanonicalWriter.TryGetKey(oldList[i], entry, out _) ? new KeyedRow(entry, oldList[i]) : outer;
				EmitRemoved(oldList[i], oldPath.Child(i), rowKey, removals);
			}
		}

		Flush(removals, additions);
	}

	/// <summary>Tells whether the rows or elements that matched keep their relative order, which decides how the additions to their list are addressed in the patch.</summary>
	/// <param name="partners">For each row or element of the new list, the index of its partner in the old list, or <see cref="NO_PARTNER"/>.</param>
	/// <returns><see langword="true"/> when the indexes of the partners rise with the index in the new list.</returns>
	private static bool KeepsOrder(int[] partners)
	{
		int last = NO_PARTNER;
		foreach (int partner in partners)
		{
			if (partner == NO_PARTNER)
			{
				continue;
			}

			if (partner < last)
			{
				return false;
			}

			last = partner;
		}

		return true;
	}

	/// <summary>Gives the path in the patch of an addition to a list.</summary>
	/// <param name="listPath">The position of the list in the old document.</param>
	/// <param name="index">The index of the added row or element in the new list.</param>
	/// <param name="keepsOrder">Whether the rows or elements that matched keep their relative order.</param>
	/// <returns>The path of the index itself when the patched list is built in the order of the new list: the removals leave the rows that matched in their order, and the additions, which come in rising order of index, then land at their index. Otherwise the path of the append token.</returns>
	private static PathNode AdditionPath(PathNode listPath, int index, bool keepsOrder) => keepsOrder ? listPath.Child(index) : listPath.Child(APPEND_TOKEN);

	private void Flush(List<PatchOperation> removals, List<PatchOperation> additions)
	{
		for (int i = removals.Count - 1; i >= 0; i--)
		{
			_operations.Add(removals[i]);
		}

		_operations.AddRange(additions);
	}

	private bool Reserve()
	{
		if (_truncated)
		{
			return false;
		}

		if (_changes.Count >= _options.MaxChanges)
		{
			_truncated = true;
			return false;
		}

		return true;
	}

	private static string? Describe(KeyedRow row) => row.Entry is null ? null : CanonicalWriter.DescribeKey(row.Entry, row.Row);

	private void EmitChanged(JsonNode? oldNode, JsonNode? newNode, PathNode oldPath, PathNode newPath, KeyedRow row)
	{
		if (!Reserve())
		{
			return;
		}

		string oldPointer = oldPath.ToPointer();
		JsonNode? newValue = JsonClones.Clone(newNode);
		_changes.Add(new StructuredChange
		{
			Kind = StructuredChangeKind.Changed,
			OldPath = oldPointer,
			NewPath = newPath.ToPointer(),
			RowKey = Describe(row),
			OldValue = JsonClones.Clone(oldNode),
			NewValue = newValue,
		});
		_changed++;
		_operations.Add(new PatchOperation(PatchOperationKind.Replace, oldPointer, newValue));
	}

	private void EmitAdded(JsonNode? newNode, PathNode newPath, PathNode patchPath, KeyedRow row, List<PatchOperation>? sink)
	{
		if (!Reserve())
		{
			return;
		}

		JsonNode? newValue = JsonClones.Clone(newNode);
		_changes.Add(new StructuredChange
		{
			Kind = StructuredChangeKind.Added,
			NewPath = newPath.ToPointer(),
			RowKey = Describe(row),
			NewValue = newValue,
		});
		_added++;
		(sink ?? _operations).Add(new PatchOperation(PatchOperationKind.Add, patchPath.ToPointer(), newValue));
	}

	private void EmitRemoved(JsonNode? oldNode, PathNode oldPath, KeyedRow row, List<PatchOperation>? sink)
	{
		if (!Reserve())
		{
			return;
		}

		string oldPointer = oldPath.ToPointer();
		_changes.Add(new StructuredChange
		{
			Kind = StructuredChangeKind.Removed,
			OldPath = oldPointer,
			RowKey = Describe(row),
			OldValue = JsonClones.Clone(oldNode),
		});
		_removed++;
		(sink ?? _operations).Add(new PatchOperation(PatchOperationKind.Remove, oldPointer, null));
	}
}
