// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Pointer.Internal;

namespace GoldBull.Json.Patch.Internal;

/// <summary>
/// The equality of RFC 6902 section 4.6, without recursion.
/// </summary>
internal static class JsonValueEquality
{
	/// <summary>
	/// Determines whether two trees hold the same JSON value: numbers by value, object members whatever their order and by
	/// their exact names.
	/// </summary>
	internal static bool AreEqual(JsonNode? first, JsonNode? second, WorkBudget budget)
	{
		budget.Charge(1);
		Stack<(JsonNode? First, JsonNode? Second)> open = new();
		open.Push((first, second));
		while (open.TryPop(out (JsonNode? First, JsonNode? Second) pair))
		{
			switch (pair.First, pair.Second)
			{
				case (null, null):
					break;
				case (JsonObject left, JsonObject right) when left.Count == right.Count:
					budget.Charge(left.Count);
					foreach (KeyValuePair<string, JsonNode?> member in left)
					{
						// The object's own comparison may ignore case.
						if (!PointerResolver.TryGetMember(right, member.Key, out JsonNode? other))
						{
							return false;
						}

						open.Push((member.Value, other));
					}

					break;
				case (JsonArray left, JsonArray right) when left.Count == right.Count:
					budget.Charge(left.Count);
					for (int index = 0; index < left.Count; index++)
					{
						open.Push((left[index], right[index]));
					}

					break;

				// DeepEquals is exact for numbers, and does not recurse for two values.
				case (JsonValue left, JsonValue right) when JsonNode.DeepEquals(left, right):
					break;
				default:
					return false;
			}
		}

		return true;
	}
}
