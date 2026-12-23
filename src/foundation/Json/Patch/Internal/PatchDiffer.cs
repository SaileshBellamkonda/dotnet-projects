// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Internal;
using GoldBull.Json.Pointer;
using GoldBull.Json.Pointer.Internal;

namespace GoldBull.Json.Patch.Internal;

/// <summary>
/// Computes the operations that turn one document into another.
/// </summary>
/// <remarks>
/// <para>
/// Object members are removed, added or changed by their exact names, and array items are compared by index. Every
/// operation at one place is independent of those below the other places, so the order in which places are visited does
/// not matter. The walk is a loop.
/// </para>
/// </remarks>
internal sealed class PatchDiffer
{
	private readonly JsonPatchOptions _options;
	private readonly List<JsonPatchOperation> _operations = [];
	private readonly Stack<(JsonNode Source, JsonNode Target, JsonPointer Path)> _open = new();

	private PatchDiffer(JsonPatchOptions options)
		=> _options = options;

	/// <summary>
	/// Returns the operations; the documents are not changed and nothing of them is kept.
	/// </summary>
	internal static JsonPatchOperation[] Diff(JsonNode? source, JsonNode? target, JsonPatchOptions options)
	{
		try
		{
			// Both trees are checked and paid for as a whole, so the walk only meets what can be read and copied.
			WorkBudget budget = new(options.MaxWork);
			_ = PatchTree.Measure(source, options.MaxDocumentDepth, budget);
			_ = PatchTree.Measure(target, options.MaxDocumentDepth, budget);

			PatchDiffer differ = new(options);
			differ.Compare(source, target, JsonPointer.Root);
			while (differ._open.TryPop(out (JsonNode Source, JsonNode Target, JsonPointer Path) next))
			{
				differ.CompareChildren(next.Source, next.Target, next.Path);
			}

			return [.. differ._operations];
		}
		catch (Exception exception) when (exception is JsonPointerException || PatchTree.IsContentFailure(exception))
		{
			throw new JsonPatchException($"The documents cannot be compared. {exception.Message}", exception);
		}
	}

	// Two objects or two arrays are compared child by child; anything else that differs is replaced.
	private void Compare(JsonNode? source, JsonNode? target, JsonPointer path)
	{
		if ((source, target) is (JsonObject, JsonObject) or (JsonArray, JsonArray))
		{
			_open.Push((source!, target!, path));
		}
		else if (!IsSameScalar(source, target))
		{
			Emit(JsonPatchOperationKind.Replace, path, target);
		}
	}

	private static bool IsSameScalar(JsonNode? source, JsonNode? target)
		=> source is null ? target is null : source is JsonValue && target is JsonValue && JsonNode.DeepEquals(source, target);

	// A child that is the same scalar needs no pointer.
	private void CompareChild(JsonNode? source, JsonNode? target, JsonPointer parent, string token)
	{
		if (!IsSameScalar(source, target))
		{
			Compare(source, target, parent.Append(token));
		}
	}

	private void CompareChildren(JsonNode source, JsonNode target, JsonPointer path)
	{
		if (source is JsonObject before)
		{
			CompareMembers(before, (JsonObject)target, path);
		}
		else
		{
			CompareItems((JsonArray)source, (JsonArray)target, path);
		}
	}

	private void CompareMembers(JsonObject source, JsonObject target, JsonPointer path)
	{
		PatchTree.CheckCasings(target, JsonCloner.OptionsOf(source, out _)?.PropertyNameCaseInsensitive == true);

		// The removals come first: an object that ignores case cannot hold a name before its other casing is gone.
		foreach (string name in source.Select(member => member.Key).Order(StringComparer.Ordinal))
		{
			if (!PointerResolver.TryGetMember(target, name, out _))
			{
				Emit(JsonPatchOperationKind.Remove, path.Append(name), value: null);
			}
		}

		foreach (KeyValuePair<string, JsonNode?> member in target)
		{
			if (PointerResolver.TryGetMember(source, member.Key, out JsonNode? before))
			{
				CompareChild(before, member.Value, path, member.Key);
			}
			else
			{
				Emit(JsonPatchOperationKind.Add, path.Append(member.Key), member.Value);
			}
		}
	}

	private void CompareItems(JsonArray source, JsonArray target, JsonPointer path)
	{
		int common = Math.Min(source.Count, target.Count);
		for (int index = 0; index < common; index++)
		{
			CompareChild(source[index], target[index], path, index.ToString(CultureInfo.InvariantCulture));
		}

		// From the end, so that the indexes of the items still to be removed stay as they are.
		for (int index = source.Count - 1; index >= common; index--)
		{
			Emit(JsonPatchOperationKind.Remove, path.Append(index), value: null);
		}

		for (int index = common; index < target.Count; index++)
		{
			Emit(JsonPatchOperationKind.Add, path.Append("-"), target[index]);
		}
	}

	private void Emit(JsonPatchOperationKind kind, JsonPointer path, JsonNode? value)
	{
		if (_operations.Count == _options.MaxOperations)
		{
			throw new JsonPatchException($"The patch would have more than {_options.MaxOperations} operations.");
		}

		_operations.Add(new(kind, path, from: null, value is null ? null : Keep(value)));
	}

	// The operation's own copy, read once so that several threads can read it afterwards.
	private JsonNode Keep(JsonNode value)
	{
		JsonNode copy = JsonCloner.Clone(value);
		_ = PatchTree.Measure(copy, _options.MaxDocumentDepth);
		return copy;
	}
}
