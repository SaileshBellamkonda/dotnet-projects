// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Internal;

namespace GoldBull.Json.Patch.Internal;

/// <summary>
/// Applies a merge patch by building a new document.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is removed from or changed in a tree, so the cost is that of the members of both documents. The walk is a loop.
/// Both documents are checked against <see cref="JsonPatchOptions.MaxDocumentDepth"/> and every node of them is paid for
/// from <see cref="JsonPatchOptions.MaxWork"/> before anything is built.
/// </para>
/// <para>Specification: RFC 7396 section 2.</para>
/// </remarks>
internal static class MergePatchExecutor
{
	/// <summary>
	/// Returns the copy of a patch document that a patch keeps, read once so that several threads can read it afterwards.
	/// </summary>
	internal static JsonNode? Keep(JsonNode? document, JsonPatchOptions options)
	{
		if (document is null)
		{
			return null;
		}

		try
		{
			_ = PatchTree.Measure(document, options.MaxDocumentDepth);
			JsonNode copy = JsonCloner.Clone(document);
			_ = PatchTree.Measure(copy, options.MaxDocumentDepth);
			return copy;
		}
		catch (Exception exception) when (PatchTree.IsContentFailure(exception))
		{
			throw new JsonPatchException($"The merge patch cannot be read. {exception.Message}", exception);
		}
	}

	/// <summary>
	/// Returns the new document; neither of the two that are given is changed.
	/// </summary>
	internal static JsonNode? Apply(JsonNode? patch, JsonNode? target, JsonPatchOptions options)
	{
		try
		{
			// A patch that is not an object replaces the target, which is then not read at all.
			WorkBudget budget = new(options.MaxWork);
			_ = PatchTree.Measure(patch, options.MaxDocumentDepth, budget);
			if (patch is JsonObject)
			{
				_ = PatchTree.Measure(target, options.MaxDocumentDepth, budget);
			}

			return Merge(patch, target);
		}
		catch (Exception exception) when (PatchTree.IsContentFailure(exception))
		{
			// A repeated name, or a second casing of one in an object that ignores case.
			throw new JsonPatchException($"The merge patch cannot be applied. {exception.Message}", exception);
		}
	}

	private static JsonNode? Merge(JsonNode? patch, JsonNode? target)
	{
		if (patch is not JsonObject members)
		{
			return patch is null ? null : JsonCloner.Clone(patch);
		}

		int above = 0;
		JsonNodeOptions? nodeOptions = target is null ? null : JsonCloner.OptionsOf(target, out above);
		Stack<Frame> open = new();
		open.Push(new(string.Empty, target as JsonObject, members, nodeOptions));
		while (true)
		{
			Frame frame = open.Peek();
			if (frame.TryNext(out Step step))
			{
				if (step.Patch is JsonObject inner)
				{
					JsonObject? before = step.Target as JsonObject;
					bool near = before is not null && above + open.Count <= JsonCloner.MAX_OPTIONS_DEPTH;
					open.Push(new(step.Name, before, inner, near ? before!.Options : frame.Options));
				}
				else
				{
					JsonNode? value = step.Patch ?? step.Target;
					frame.Add(step.Name, value is null ? null : JsonCloner.Clone(value));
				}

				continue;
			}

			// A node is attached only when it is complete, as in JsonCloner.
			_ = open.Pop();
			JsonObject built = frame.Build();
			if (open.Count == 0)
			{
				return built;
			}

			open.Peek().Add(frame.Name, built);
		}
	}

	// What becomes of one member: a copy of Target when there is no Patch, else the two merged.
	private readonly record struct Step(string Name, JsonNode? Target, JsonNode? Patch);

	private sealed class Frame
	{
		private readonly List<Step> _steps = [];
		private readonly List<KeyValuePair<string, JsonNode?>> _built = [];
		private int _next;

		internal Frame(string name, JsonObject? target, JsonObject patch, JsonNodeOptions? options)
		{
			Name = name;
			Options = options;
			Dictionary<string, JsonNode?> changes = new(patch, StringComparer.Ordinal);
			foreach ((string member, JsonNode? value) in target ?? Enumerable.Empty<KeyValuePair<string, JsonNode?>>())
			{
				if (!changes.Remove(member, out JsonNode? change))
				{
					_steps.Add(new(member, value, null));
				}
				else if (change is not null)
				{
					_steps.Add(new(member, value, change));
				}
			}

			// The new members, in the order of the patch. A null one has nothing to remove.
			foreach ((string member, JsonNode? value) in patch)
			{
				if (value is not null && changes.ContainsKey(member))
				{
					_steps.Add(new(member, null, value));
				}
			}
		}

		internal string Name { get; }

		internal JsonNodeOptions? Options { get; }

		internal bool TryNext(out Step step)
		{
			bool more = _next < _steps.Count;
			step = more ? _steps[_next++] : default;
			return more;
		}

		internal void Add(string name, JsonNode? value)
			=> _built.Add(new(name, value));

		internal JsonObject Build()
		{
			JsonObject members = new(Options);
			foreach (KeyValuePair<string, JsonNode?> member in _built)
			{
				members.Add(member.Key, member.Value);
			}

			return members;
		}
	}
}
