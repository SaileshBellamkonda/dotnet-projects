// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Internal;
using GoldBull.Json.Pointer;
using GoldBull.Json.Pointer.Internal;

namespace GoldBull.Json.Patch.Internal;

/// <summary>
/// Reads the operations of a patch document.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 6902 sections 3 and 4.</para>
/// </remarks>
internal static class PatchReader
{
	/// <summary>
	/// Reads the array of operations, keeping nothing of the given node.
	/// </summary>
	internal static JsonPatchOperation[] Read(JsonNode? document, JsonPatchOptions options)
	{
		if (document is not JsonArray items)
		{
			throw new JsonPatchException("A JSON Patch is an array of operations.");
		}

		if (items.Count > options.MaxOperations)
		{
			throw new JsonPatchException($"The patch has more than {options.MaxOperations} operations.");
		}

		JsonPatchOperation[] operations = new JsonPatchOperation[items.Count];
		for (int index = 0; index < operations.Length; index++)
		{
			string? path = null;
			try
			{
				operations[index] = ReadOperation(items[index], options, out path);
			}
			catch (Exception exception) when (exception is JsonPatchException || PatchTree.IsContentFailure(exception))
			{
				throw new JsonPatchException($"Operation {index}: {exception.Message}", exception) { OperationIndex = index, Path = path };
			}
		}

		return operations;
	}

	private static JsonPatchOperation ReadOperation(JsonNode? node, JsonPatchOptions options, out string? pathText)
	{
		pathText = null;
		if (node is not JsonObject members)
		{
			throw new JsonPatchException("An operation is an object.");
		}

		// Throws for a repeated name.
		_ = members.Count;

		// The path is read first, so that every later failure can name it.
		if (TryGetString(members, "path", out string? text))
		{
			pathText = text;
		}

		if (!TryGetString(members, "op", out string? name))
		{
			throw new JsonPatchException("The \"op\" member is missing or is not a text.");
		}

		JsonPatchOperationKind kind = name switch
		{
			"add" => JsonPatchOperationKind.Add,
			"remove" => JsonPatchOperationKind.Remove,
			"replace" => JsonPatchOperationKind.Replace,
			"move" => JsonPatchOperationKind.Move,
			"copy" => JsonPatchOperationKind.Copy,
			"test" => JsonPatchOperationKind.Test,
			_ => throw new JsonPatchException($"'{name}' is not an operation."),
		};

		JsonPointer path = Pointer(pathText, "path");
		JsonPointer? from = null;
		if (kind is JsonPatchOperationKind.Move or JsonPatchOperationKind.Copy)
		{
			_ = TryGetString(members, "from", out string? source);
			from = Pointer(source, "from");
		}

		JsonNode? value = null;
		if (kind is JsonPatchOperationKind.Add or JsonPatchOperationKind.Replace or JsonPatchOperationKind.Test)
		{
			if (!PointerResolver.TryGetMember(members, "value", out JsonNode? given))
			{
				throw new JsonPatchException("The \"value\" member is missing.");
			}

			value = Keep(given, options.MaxDocumentDepth);
		}

		return new(kind, path, from, value);
	}

	// A copy of the patch's own, which several threads may read.
	private static JsonNode? Keep(JsonNode? value, int maxDepth)
	{
		if (value is null)
		{
			return null;
		}

		_ = PatchTree.Measure(value, maxDepth);
		JsonNode copy = JsonCloner.Clone(value);

		// Reading the copy once now builds what System.Text.Json would otherwise build on a first, unguarded, read.
		_ = PatchTree.Measure(copy, maxDepth);
		return copy;
	}

	private static bool TryGetString(JsonObject members, string name, [NotNullWhen(true)] out string? text)
	{
		text = null;
		return PointerResolver.TryGetMember(members, name, out JsonNode? node) && node is JsonValue value && value.TryGetValue(out text);
	}

	private static JsonPointer Pointer(string? text, string member)
	{
		if (text is null)
		{
			throw new JsonPatchException($"The \"{member}\" member is missing or is not a text.");
		}

		return JsonPointer.TryParse(text, out JsonPointer? pointer, out JsonPointerException? error)
			? pointer
			: throw new JsonPatchException($"The \"{member}\" member is not a JSON Pointer. {error.Message}", error);
	}
}
