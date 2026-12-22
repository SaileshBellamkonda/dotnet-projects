// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Internal;

namespace GoldBull.Json.Patch.Internal;

/// <summary>
/// Computes the merge patch that turns one document into another.
/// </summary>
/// <remarks>
/// <para>
/// Two objects are compared member by member, by exact names; anything else that differs is taken whole from the target.
/// A <c>null</c> member of a patch removes, so a target member that is <c>null</c> has to be there already. That holds for
/// members reached through objects only: an array is taken as it is, with whatever its objects hold. The walk is a loop.
/// </para>
/// <para>Specification: RFC 7396 section 2.</para>
/// </remarks>
internal static class MergePatchDiffer
{
	/// <summary>
	/// Returns the patch document; the two documents are not changed and nothing of them is kept.
	/// </summary>
	internal static JsonNode? Diff(JsonNode? source, JsonNode? target, JsonPatchOptions options)
	{
		try
		{
			// Both trees are checked and paid for as a whole, so the walk only meets what can be read and copied.
			WorkBudget budget = new(options.MaxWork);
			_ = PatchTree.Measure(source, options.MaxDocumentDepth, budget);
			_ = PatchTree.Measure(target, options.MaxDocumentDepth, budget);

			JsonNode? patch = target is JsonObject members
				? Compare(source as JsonObject, members, IgnoresCase(source, inherited: false), budget)
				: target is null ? null : JsonCloner.Clone(target);

			// Read once, so that several threads can read it afterwards.
			_ = PatchTree.Measure(patch, options.MaxDocumentDepth);
			return patch;
		}
		catch (Exception exception) when (PatchTree.IsContentFailure(exception))
		{
			throw new JsonPatchException($"The documents cannot be compared. {exception.Message}", exception);
		}
	}

	// MergePatchExecutor gives an object the options of the one in the source, and a new object those of the one around it.
	private static bool IgnoresCase(JsonNode? source, bool inherited)
		=> source is null ? inherited : JsonCloner.OptionsOf(source, out _)?.PropertyNameCaseInsensitive == true;

	private static JsonObject Compare(JsonObject? source, JsonObject target, bool ignoreCase, WorkBudget budget)
	{
		Stack<Frame> open = new();
		open.Push(new(string.Empty, source, target, ignoreCase));
		while (true)
		{
			Frame frame = open.Peek();
			if (frame.TryNext(out string name, out JsonNode? before, out bool existed, out JsonNode? after))
			{
				if (after is null)
				{
					// The member stays as it is, or the patch cannot say what is wanted.
					if (!existed || before is not null)
					{
						throw new JsonPatchException($"A merge patch cannot set the member '{name}' to null: null removes a member.");
					}
				}
				else if (after is JsonObject inner)
				{
					JsonObject? old = before as JsonObject;
					open.Push(new(name, old, inner, IgnoresCase(old, frame.IgnoreCase)));
				}
				else if (!existed || !JsonValueEquality.AreEqual(before, after, budget))
				{
					frame.Patch.Add(name, JsonCloner.Clone(after));
				}

				continue;
			}

			// A node is attached only when it is complete, as in JsonCloner.
			_ = open.Pop();
			if (open.Count == 0)
			{
				return frame.Patch;
			}

			// Two objects without a difference need no member; an object that is new is a member also when it is empty.
			if (frame.Patch.Count > 0 || !frame.Merges)
			{
				open.Peek().Patch.Add(frame.Name, frame.Patch);
			}
		}
	}

	private sealed class Frame
	{
		private readonly Dictionary<string, JsonNode?> _before;
		private readonly IEnumerator<KeyValuePair<string, JsonNode?>> _after;

		internal Frame(string name, JsonObject? source, JsonObject target, bool ignoreCase)
		{
			PatchTree.CheckCasings(target, ignoreCase);
			Name = name;
			IgnoreCase = ignoreCase;
			Merges = source is not null;
			_before = new(source ?? Enumerable.Empty<KeyValuePair<string, JsonNode?>>(), StringComparer.Ordinal);
			Dictionary<string, JsonNode?> wanted = new(target, StringComparer.Ordinal);

			// The removals come first: an object that ignores case cannot hold a name before its other casing is gone.
			foreach (string removed in _before.Keys.Where(member => !wanted.ContainsKey(member)))
			{
				Patch.Add(removed, null);
			}

			_after = target.GetEnumerator();
		}

		internal string Name { get; }

		/// <summary>
		/// Gets a value indicating whether the object in the result ignores the case of names.
		/// </summary>
		internal bool IgnoreCase { get; }

		/// <summary>
		/// Gets a value indicating whether the object is merged into one of the source.
		/// </summary>
		internal bool Merges { get; }

		internal JsonObject Patch { get; } = [];

		internal bool TryNext(out string name, out JsonNode? before, out bool existed, out JsonNode? after)
		{
			if (!_after.MoveNext())
			{
				(name, before, existed, after) = (string.Empty, null, false, null);
				return false;
			}

			(name, after) = _after.Current;
			existed = _before.TryGetValue(name, out before);
			return true;
		}
	}
}
