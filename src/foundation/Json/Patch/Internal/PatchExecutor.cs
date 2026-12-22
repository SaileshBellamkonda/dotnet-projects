// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Internal;
using GoldBull.Json.Pointer;
using GoldBull.Json.Pointer.Internal;

namespace GoldBull.Json.Patch.Internal;

/// <summary>
/// Applies the operations of a patch to a copy of a document.
/// </summary>
/// <remarks>
/// <para>
/// The document being built is never deeper than <see cref="JsonPatchOptions.MaxDocumentDepth"/>, and every copy,
/// comparison and move is paid for from <see cref="JsonPatchOptions.MaxWork"/> before it is made.
/// </para>
/// <para>Specification: RFC 6902 sections 4 and 5.</para>
/// </remarks>
internal sealed class PatchExecutor
{
	private readonly int _maxDepth;
	private readonly WorkBudget _budget;

	private PatchExecutor(JsonPatchOptions options)
	{
		_maxDepth = options.MaxDocumentDepth;
		_budget = new(options.MaxWork);
	}

	/// <summary>
	/// Returns the changed copy; the document that is given is never changed.
	/// </summary>
	internal static JsonNode? Apply(IReadOnlyList<JsonPatchOperation> operations, JsonNode? document, JsonPatchOptions options)
	{
		PatchExecutor executor = new(options);
		JsonNode? current;
		try
		{
			current = executor.Copy(document, level: 0);
		}
		catch (Exception exception) when (PatchTree.IsContentFailure(exception))
		{
			throw new JsonPatchException("The document cannot be read.", exception);
		}

		for (int index = 0; index < operations.Count; index++)
		{
			JsonPatchOperation operation = operations[index];
			try
			{
				current = executor.Run(operation, current);
			}
			catch (Exception exception) when (exception is JsonPatchException || PatchTree.IsContentFailure(exception))
			{
				throw new JsonPatchException($"Operation {index}: {exception.Message}", exception) { OperationIndex = index, Path = operation.Path.ToString() };
			}
		}

		return current;
	}

	private JsonNode? Run(JsonPatchOperation operation, JsonNode? document)
	{
		_budget.Charge(1);
		JsonPointer path = operation.Path;
		switch (operation.Kind)
		{
			case JsonPatchOperationKind.Add:
				return Add(document, path, Copy(operation.StoredValue, path.Segments.Count));
			case JsonPatchOperationKind.Remove:
				Remove(document, path);
				return document;
			case JsonPatchOperationKind.Replace:
				return Replace(document, path, Copy(operation.StoredValue, path.Segments.Count));
			case JsonPatchOperationKind.Move:
				return Move(document, operation.From!, path);
			case JsonPatchOperationKind.Copy:
				return Add(document, path, Copy(Read(document, operation.From!), path.Segments.Count));
			default:
				if (!JsonValueEquality.AreEqual(Read(document, path), operation.StoredValue, _budget))
				{
					throw new JsonPatchException("The test failed: the value is another one.");
				}

				return document;
		}
	}

	// Measures and pays for a tree that is to sit below "level" arrays and objects.
	private void Measure(JsonNode? node, int level)
		=> PatchTree.Measure(node, Math.Max(_maxDepth - level, 0), _budget);

	private JsonNode? Copy(JsonNode? node, int level)
	{
		if (node is null)
		{
			return null;
		}

		Measure(node, level);
		return JsonCloner.Clone(node);
	}

	private static JsonNode? Read(JsonNode? document, JsonPointer pointer)
		=> pointer.TryGet(document, out JsonNode? value)
			? value
			: throw new JsonPatchException($"There is no value at '{pointer}'.");

	// The value has no parent: it is new, a copy, or was just removed.
	private JsonNode? Add(JsonNode? document, JsonPointer path, JsonNode? value)
	{
		if (path.IsRoot)
		{
			return value;
		}

		ChargeShift(document, path);
		return document is not null && PointerResolver.TryInsert(document, path, value)
			? document
			: throw new JsonPatchException($"Nothing can be added at '{path}'.");
	}

	private void Remove(JsonNode? document, JsonPointer path)
	{
		ChargeShift(document, path);
		if (document is null || !path.TryRemove(document))
		{
			throw new JsonPatchException($"There is nothing to remove at '{path}'.");
		}
	}

	// Inserting into or removing from an array moves every item after the place.
	private void ChargeShift(JsonNode? document, JsonPointer path)
	{
		if (PointerResolver.TryGetParent(document, path, out JsonNode? parent)
			&& parent is JsonArray items
			&& int.TryParse(path.Segments[^1], NumberStyles.None, CultureInfo.InvariantCulture, out int index))
		{
			_budget.Charge(Math.Max(items.Count - index, 0));
		}
	}

	private static JsonNode? Replace(JsonNode? document, JsonPointer path, JsonNode? value)
	{
		_ = Read(document, path);
		if (path.IsRoot)
		{
			return value;
		}

		// The target exists, so setting it replaces it.
		_ = path.TrySet(document!, value);
		return document;
	}

	private JsonNode? Move(JsonNode? document, JsonPointer from, JsonPointer path)
	{
		JsonNode? value = Read(document, from);
		if (from.Equals(path))
		{
			return document;
		}

		// Section 4.4: a location cannot be moved into one of its children.
		if (IsProperPrefix(from, path))
		{
			throw new JsonPatchException($"'{from}' cannot be moved into its own child.");
		}

		// The value may land deeper than it was.
		Measure(value, path.Segments.Count);
		Remove(document, from);

		// The value has left its parent, so it can also be the document.
		return Add(document, path, value);
	}

	private static bool IsProperPrefix(JsonPointer prefix, JsonPointer pointer)
		=> prefix.Segments.Count < pointer.Segments.Count
			&& prefix.Segments.SequenceEqual(pointer.Segments.Take(prefix.Segments.Count), StringComparer.Ordinal);
}
