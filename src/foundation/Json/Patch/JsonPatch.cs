// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Patch.Internal;

namespace GoldBull.Json.Patch;

/// <summary>
/// A JSON Patch as RFC 6902 defines it: operations that change a document, applied in order.
/// </summary>
/// <remarks>
/// <para>
/// A patch is immutable and thread-safe. Applying it never changes the document it is given: the result is a new one, and
/// when an operation fails there is no result at all.
/// </para>
/// <para>Specification: RFC 6902.</para>
/// </remarks>
public sealed class JsonPatch
{
	private JsonPatch(JsonPatchOperation[] operations)
		=> Operations = Array.AsReadOnly(operations);

	/// <summary>
	/// Gets the operations in the order they are applied.
	/// </summary>
	/// <value>A read-only list.</value>
	public IReadOnlyList<JsonPatchOperation> Operations { get; }

	/// <summary>
	/// Reads a patch from a node.
	/// </summary>
	/// <param name="document">An array of operation objects. Members an operation does not define are ignored.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The patch, which keeps no reference to the node.</returns>
	/// <exception cref="JsonPatchException">Thrown when the node is not a valid patch or exceeds a limit.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public static JsonPatch Parse(JsonNode? document, JsonPatchOptions? options = null)
		=> new(PatchReader.Read(document, JsonPatchOptions.Checked(options)));

	/// <summary>
	/// Reads a patch from JSON text.
	/// </summary>
	/// <param name="json">The patch document.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The patch.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is <see langword="null"/>.</exception>
	/// <exception cref="JsonException">Thrown when <paramref name="json"/> is not valid JSON.</exception>
	/// <exception cref="JsonPatchException">Thrown when the JSON is not a valid patch or exceeds a limit, such as being nested too deeply.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public static JsonPatch Parse([StringSyntax(StringSyntaxAttribute.Json)] string json, JsonPatchOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(json);
		JsonPatchOptions limits = JsonPatchOptions.Checked(options);

		// The array and the operation object are two levels around a value.
		int depth = (int)Math.Min(limits.MaxDocumentDepth + 2L, int.MaxValue);
		JsonNode? document;
		try
		{
			document = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = depth });
		}
		catch (JsonException exception) when (IsNestedDeeperThan(json, depth))
		{
			throw new JsonPatchException("The patch is nested too deeply.", exception);
		}

		return Parse(document, limits);
	}

	// The parser reports too much nesting as it reports bad syntax. This reads on without a depth limit, without recursion.
	private static bool IsNestedDeeperThan(string json, int depth)
	{
		Utf8JsonReader reader = new(Encoding.UTF8.GetBytes(json), new JsonReaderOptions { MaxDepth = int.MaxValue });
		try
		{
			while (reader.Read())
			{
				if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray && reader.CurrentDepth >= depth)
				{
					return true;
				}
			}
		}
		catch (JsonException)
		{
			// The text is not JSON before it gets that deep.
		}

		return false;
	}

	/// <summary>
	/// Reads a patch from a node and reports failure without throwing.
	/// </summary>
	/// <param name="document">An array of operation objects.</param>
	/// <param name="result">The patch when the method returns <see langword="true"/>.</param>
	/// <param name="error">Why the node is not a patch when the method returns <see langword="false"/>.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns><see langword="true"/> when the node is a patch within the limits.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public static bool TryParse(JsonNode? document, [NotNullWhen(true)] out JsonPatch? result, [NotNullWhen(false)] out JsonPatchException? error, JsonPatchOptions? options = null)
	{
		try
		{
			result = Parse(document, options);
			error = null;
			return true;
		}
		catch (JsonPatchException exception)
		{
			result = null;
			error = exception;
			return false;
		}
	}

	/// <summary>
	/// Reads a patch from JSON text and reports failure without throwing.
	/// </summary>
	/// <param name="json">The patch document.</param>
	/// <param name="result">The patch when the method returns <see langword="true"/>.</param>
	/// <param name="error">Why the text is not a patch when the method returns <see langword="false"/>.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns><see langword="true"/> when the text is a patch within the limits.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public static bool TryParse([StringSyntax(StringSyntaxAttribute.Json)] string json, [NotNullWhen(true)] out JsonPatch? result, [NotNullWhen(false)] out JsonPatchException? error, JsonPatchOptions? options = null)
	{
		try
		{
			result = Parse(json, options);
			error = null;
			return true;
		}
		catch (JsonPatchException exception)
		{
			error = exception;
		}
		catch (JsonException exception)
		{
			error = new("The text is not valid JSON.", exception);
		}

		result = null;
		return false;
	}

	/// <summary>
	/// Computes a patch that turns one document into another.
	/// </summary>
	/// <remarks>
	/// <para>The patch is correct but not minimal: array items are compared by index and no move or copy is detected.</para>
	/// <para>
	/// On a <see cref="JsonObject"/> of the source with case-insensitive names there is no patch when the target has two names
	/// that differ only in case, because the object cannot hold both. Renaming a member by case works.
	/// </para>
	/// </remarks>
	/// <param name="source">The document the patch is applied to.</param>
	/// <param name="target">The document it gives.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The patch.</returns>
	/// <exception cref="JsonPatchException">Thrown when the change cannot be applied to the source or a limit is exceeded.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public static JsonPatch CreateDiff(JsonNode? source, JsonNode? target, JsonPatchOptions? options = null)
		=> new(PatchDiffer.Diff(source, target, JsonPatchOptions.Checked(options)));

	/// <summary>
	/// Applies the operations to a copy of a document.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Member names are compared code point by code point. On a <see cref="JsonObject"/> with case-insensitive names,
	/// adding, copying or moving to a name that differs only in case from a member fails, because the object cannot hold both.
	/// </para>
	/// </remarks>
	/// <param name="document">The document, or <see langword="null"/> for the JSON value <c>null</c>. It is not changed.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The changed copy, or <see langword="null"/> for the JSON value <c>null</c>.</returns>
	/// <exception cref="JsonPatchException">Thrown when an operation fails or a limit is exceeded.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public JsonNode? Apply(JsonNode? document, JsonPatchOptions? options = null)
		=> PatchExecutor.Apply(Operations, document, JsonPatchOptions.Checked(options));

	/// <summary>
	/// Applies the operations to a copy of a document and reports failure without throwing.
	/// </summary>
	/// <param name="document">The document. It is not changed.</param>
	/// <param name="result">The changed copy when the method returns <see langword="true"/>.</param>
	/// <param name="error">Why the patch could not be applied when the method returns <see langword="false"/>.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns><see langword="true"/> when every operation succeeded.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public bool TryApply(JsonNode? document, out JsonNode? result, [NotNullWhen(false)] out JsonPatchException? error, JsonPatchOptions? options = null)
	{
		try
		{
			result = Apply(document, options);
			error = null;
			return true;
		}
		catch (JsonPatchException exception)
		{
			result = null;
			error = exception;
			return false;
		}
	}

	/// <summary>
	/// Writes the patch as the array of RFC 6902.
	/// </summary>
	/// <returns>A new array.</returns>
	public JsonArray ToJsonArray()
	{
		JsonArray document = [];
		foreach (JsonPatchOperation operation in Operations)
		{
			JsonObject members = new() { ["op"] = Name(operation.Kind) };
			if (operation.From is not null)
			{
				members.Add("from", operation.From.ToString());
			}

			members.Add("path", operation.Path.ToString());
			if (operation.Kind is JsonPatchOperationKind.Add or JsonPatchOperationKind.Replace or JsonPatchOperationKind.Test)
			{
				members.Add("value", operation.Value);
			}

			document.Add((JsonNode)members);
		}

		return document;
	}

	private static string Name(JsonPatchOperationKind kind)
		=> kind switch
		{
			JsonPatchOperationKind.Add => "add",
			JsonPatchOperationKind.Remove => "remove",
			JsonPatchOperationKind.Replace => "replace",
			JsonPatchOperationKind.Move => "move",
			JsonPatchOperationKind.Copy => "copy",
			_ => "test",
		};
}
