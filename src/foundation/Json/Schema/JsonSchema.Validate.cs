// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Json.Schema;

public sealed partial class JsonSchema
{
	private const int MAX_VALUE_DEPTH = 64;
	private const int MAX_COMPARISONS = 1_000_000;

	/// <summary>Validates a value.</summary>
	/// <param name="instance">The value.</param>
	/// <param name="violation">Receives the first rule the value breaks and where, such as <c>filter.tags[2]</c>.</param>
	/// <returns><see langword="true"/> when the value keeps to the schema.</returns>
	public bool TryValidate(JsonElement instance, [NotNullWhen(false)] out JsonSchemaViolation? violation)
	{
		Walk walk = new();
		try
		{
			Validate(_root, instance, walk, 1);
		}
		catch (InvalidOperationException)
		{
			// Half a surrogate pair in a name or a text of the value.
			walk.Fail("it holds text that is not valid.");
		}

		violation = walk.Violation;
		return violation is null;
	}

	// The whole value is walked, with or without a schema for a part, so that the depth limit holds everywhere.
	private static void Validate(Node? node, JsonElement value, Walk walk, int depth)
	{
		if (value.ValueKind is JsonValueKind.Object or JsonValueKind.Array && depth > MAX_VALUE_DEPTH)
		{
			walk.Fail("the value is nested deeper than 64.");
			return;
		}

		if (node is not null)
		{
			Check(node, value, walk);
		}

		if (walk.Violation is not null)
		{
			return;
		}

		if (value.ValueKind == JsonValueKind.Object)
		{
			foreach (JsonProperty property in value.EnumerateObject())
			{
				int mark = walk.Enter(property.Name);
				Node? child = null;
				if (node is not null && !node.Properties.TryGetValue(property.Name, out child))
				{
					child = node.Additional;
					if (node.Closed)
					{
						walk.Fail("an unknown property is not allowed.");
					}
				}

				Validate(child, property.Value, walk, depth + 1);
				walk.Leave(mark);
				if (walk.Violation is not null)
				{
					return;
				}
			}
		}
		else if (value.ValueKind == JsonValueKind.Array)
		{
			int index = 0;
			foreach (JsonElement item in value.EnumerateArray())
			{
				int mark = walk.Enter(index++);
				Validate(node?.Items, item, walk, depth + 1);
				walk.Leave(mark);
				if (walk.Violation is not null)
				{
					return;
				}
			}
		}
	}

	private static void Check(Node node, JsonElement value, Walk walk)
	{
		if (node.Types != Kinds.None && !Fits(node.Types, value))
		{
			walk.Fail("the value is not of an allowed type.");
			return;
		}

		if (node.Listed is not null && !IsListed(node, value, walk))
		{
			walk.Fail("the value is not one of the listed values.");
			return;
		}

		switch (value.ValueKind)
		{
			case JsonValueKind.String when node.MinLength is not null || node.MaxLength is not null:
				long length = 0;
				// A JSON string always has a value.
				foreach (Rune _ in value.GetString()!.EnumerateRunes())
				{
					length++;
				}

				if (length < node.MinLength)
				{
					walk.Fail("the text is shorter than allowed.");
				}
				else if (length > node.MaxLength)
				{
					walk.Fail("the text is longer than allowed.");
				}

				break;

			case JsonValueKind.Number:
				if (node.Minimum is { } minimum && Compare(value, minimum) < 0)
				{
					walk.Fail("the number is below the minimum.");
				}
				else if (node.Maximum is { } maximum && Compare(value, maximum) > 0)
				{
					walk.Fail("the number is above the maximum.");
				}

				break;

			case JsonValueKind.Object when node.Required.Length > 0:
				HashSet<string> present = new(value.EnumerateObject().Select(property => property.Name), StringComparer.Ordinal);
				foreach (string name in node.Required)
				{
					if (!present.Contains(name))
					{
						_ = walk.Enter(name);
						walk.Fail("a required property is missing.");
						return;
					}
				}

				break;

			default:
				break;
		}
	}

	private static bool Fits(Kinds types, JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.Object => types.HasFlag(Kinds.Object),
		JsonValueKind.Array => types.HasFlag(Kinds.Array),
		JsonValueKind.String => types.HasFlag(Kinds.String),
		JsonValueKind.Number => types.HasFlag(Kinds.Number) || (types.HasFlag(Kinds.Integer) && IsInteger(value)),
		JsonValueKind.True or JsonValueKind.False => types.HasFlag(Kinds.Boolean),
		JsonValueKind.Null => types.HasFlag(Kinds.Null),
		_ => false,
	};

	private static bool IsInteger(JsonElement number)
		=> number.TryGetDecimal(out decimal exact) ? exact == Math.Truncate(exact) : double.IsInteger(Approximate(number));

	private static int Compare(JsonElement number, JsonElement bound)
		=> number.TryGetDecimal(out decimal exact) && bound.TryGetDecimal(out decimal limit)
			? exact.CompareTo(limit)
			: Approximate(number).CompareTo(Approximate(bound));

	// A number beyond the range of a double reads as an infinity, which compares as it should.
	private static double Approximate(JsonElement number) => double.Parse(number.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture);

	// A list of texts is a set; any other list is compared value by value, within a budget for the whole document.
	private static bool IsListed(Node node, JsonElement value, Walk walk)
	{
		if (node.ListedTexts is { } texts)
		{
			// A JSON string always has a value.
			return value.ValueKind == JsonValueKind.String && texts.Contains(value.GetString()!);
		}

		// A node without listed texts has listed values.
		foreach (JsonElement listed in node.Listed!)
		{
			if (++walk.Comparisons > MAX_COMPARISONS)
			{
				walk.Fail("the value is too large to check against the listed values.");
				return true;
			}

			if (JsonElement.DeepEquals(listed, value))
			{
				return true;
			}
		}

		return false;
	}
}
