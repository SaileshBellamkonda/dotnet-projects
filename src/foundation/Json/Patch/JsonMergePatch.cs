// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Internal;
using GoldBull.Json.Patch.Internal;

namespace GoldBull.Json.Patch;

/// <summary>
/// A JSON Merge Patch as RFC 7396 defines it: a document whose members replace those of another, and whose <c>null</c>
/// members remove them.
/// </summary>
/// <remarks>
/// <para>
/// A patch is immutable and thread-safe. Applying it never changes the document it is given. It takes the limits of
/// <see cref="JsonPatchOptions"/> and fails with <see cref="JsonPatchException"/>, as <see cref="JsonPatch"/> does;
/// <see cref="JsonPatchOptions.MaxOperations"/> and <see cref="JsonPatchException.OperationIndex"/> have no meaning here,
/// since a merge patch has no operations.
/// </para>
/// <para>Specification: RFC 7396.</para>
/// </remarks>
public sealed class JsonMergePatch
{
	private readonly JsonNode? _document;

	private JsonMergePatch(JsonNode? document)
		=> _document = document;

	/// <summary>
	/// Reads a merge patch from a node. Every JSON value is a merge patch.
	/// </summary>
	/// <param name="document">The patch document, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The patch, which keeps no reference to the node.</returns>
	/// <exception cref="JsonPatchException">Thrown when the node is nested too deeply or repeats a member name.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public static JsonMergePatch Parse(JsonNode? document, JsonPatchOptions? options = null)
		=> new(MergePatchExecutor.Keep(document, JsonPatchOptions.Checked(options)));

	/// <summary>
	/// Applies the patch to a copy of a document.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Member names are compared code point by code point. On a <see cref="JsonObject"/> with case-insensitive names,
	/// adding a name that differs only in case from a member that stays fails, because the object cannot hold both.
	/// </para>
	/// </remarks>
	/// <param name="target">The document, or <see langword="null"/> for the JSON value <c>null</c>. It is not changed.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The new document, or <see langword="null"/> for the JSON value <c>null</c>.</returns>
	/// <exception cref="JsonPatchException">Thrown when the document cannot be read or a limit is exceeded.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public JsonNode? Apply(JsonNode? target, JsonPatchOptions? options = null)
		=> MergePatchExecutor.Apply(_document, target, JsonPatchOptions.Checked(options));

	/// <summary>
	/// Gets the patch as a node.
	/// </summary>
	/// <returns>A new copy of the patch document, or <see langword="null"/> for the JSON value <c>null</c>.</returns>
	public JsonNode? ToJsonNode()
		=> _document is null ? null : JsonCloner.Clone(_document);

	/// <summary>
	/// Computes a merge patch that turns one document into another.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Two objects are compared member by member and anything else that differs is taken whole from the target. A merge
	/// patch removes a member with <c>null</c>, so it cannot set one to <c>null</c>: there is no patch when the target has a
	/// <c>null</c> member, reached through objects only, that the source does not have. <c>null</c> inside an array is kept.
	/// </para>
	/// <para>
	/// On a <see cref="JsonObject"/> of the source with case-insensitive names there is no patch when the target has two names
	/// that differ only in case, because the object cannot hold both. Renaming a member by case works.
	/// </para>
	/// </remarks>
	/// <param name="source">The document the patch is applied to.</param>
	/// <param name="target">The document it gives.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The patch, which keeps no reference to the documents.</returns>
	/// <exception cref="JsonPatchException">Thrown when a merge patch cannot express the change or a limit is exceeded.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public static JsonMergePatch CreateDiff(JsonNode? source, JsonNode? target, JsonPatchOptions? options = null)
		=> new(MergePatchDiffer.Diff(source, target, JsonPatchOptions.Checked(options)));

	/// <summary>
	/// Computes a merge patch and reports failure without throwing.
	/// </summary>
	/// <param name="source">The document the patch is applied to.</param>
	/// <param name="target">The document it gives.</param>
	/// <param name="result">The patch when the method returns <see langword="true"/>.</param>
	/// <param name="error">Why there is no patch when the method returns <see langword="false"/>.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns><see langword="true"/> when a merge patch within the limits expresses the change.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is below one.</exception>
	public static bool TryCreateDiff(JsonNode? source, JsonNode? target, [NotNullWhen(true)] out JsonMergePatch? result, [NotNullWhen(false)] out JsonPatchException? error, JsonPatchOptions? options = null)
	{
		try
		{
			result = CreateDiff(source, target, options);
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
}
