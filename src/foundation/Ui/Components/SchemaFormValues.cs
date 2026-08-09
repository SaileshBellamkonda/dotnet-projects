// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// Moves values between a JSON document and the fields of a form.
/// </summary>
internal static partial class SchemaFormValues
{
	private const string REQUIRED = "A value is required.";

	/// <summary>
	/// Fills the fields from a document, or from the suggestions of the schema when there is no document.
	/// </summary>
	/// <param name="root">The root group of the form.</param>
	/// <param name="document">The document as JSON text, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="false"/> when the form cannot show everything the document holds, so that editing it in the form
	/// would lose a part of it.
	/// </returns>
	public static bool TryLoad(SchemaFormField root, string? document)
	{
		Reset(root);

		if (string.IsNullOrWhiteSpace(document))
		{
			Suggest(root);
			return true;
		}

		return JsonText.TryParse(document, out JsonElement value, out _) && Load(root, value);
	}

	/// <summary>
	/// Writes the document the fields describe and marks what is wrong in them.
	/// </summary>
	/// <param name="root">The root group of the form.</param>
	/// <param name="valid">Whether every field is acceptable.</param>
	/// <returns>The document; fields that are not acceptable are left out of it.</returns>
	public static string Write(SchemaFormField root, out bool valid)
	{
		valid = true;
		return WriteGroup(root, ref valid).ToJsonString();
	}

	private static void Reset(SchemaFormField field)
	{
		field.Text = null;
		field.Flag = field.Kind == SchemaFieldKind.Flag && field.Required && !field.Nullable ? false : null;
		field.Implicit = field.Flag.HasValue;
		field.Choice = -1;
		field.ExplicitNull = false;
		field.EmptyText = false;
		field.Touched = false;
		field.Error = null;

		foreach (SchemaFormField child in field.Children)
		{
			Reset(child);
		}
	}

	private static void Suggest(SchemaFormField field)
	{
		if (field.Kind == SchemaFieldKind.Group)
		{
			foreach (SchemaFormField child in field.Children)
			{
				Suggest(child);
			}
		}
		else if (field.Default is { } value && value.ValueKind != JsonValueKind.Null)
		{
			// A suggestion the field cannot hold is no suggestion.
			Load(field, value);
		}
	}

	private static bool Load(SchemaFormField field, JsonElement value)
	{
		if (value.ValueKind == JsonValueKind.Null)
		{
			field.ExplicitNull = field.Nullable;
			field.Flag = null;
			return field.Nullable;
		}

		switch (field.Kind)
		{
			case SchemaFieldKind.Text when value.ValueKind == JsonValueKind.String:
				field.Text = value.GetString();
				field.EmptyText = field.Text is { Length: 0 };
				return true;
			case SchemaFieldKind.WholeNumber when value.ValueKind == JsonValueKind.Number && WholeNumber().IsMatch(value.GetRawText()):
			case SchemaFieldKind.DecimalNumber when value.ValueKind == JsonValueKind.Number:
				field.Text = value.GetRawText();
				return true;
			case SchemaFieldKind.Flag when value.ValueKind is JsonValueKind.True or JsonValueKind.False:
				field.Flag = value.GetBoolean();
				field.Implicit = false;
				return true;
			case SchemaFieldKind.Choice:
				for (int index = 0; index < field.Choices.Count; index++)
				{
					if (JsonElement.DeepEquals(field.Choices[index], value))
					{
						field.Choice = index;
						return true;
					}
				}

				return false;
			case SchemaFieldKind.Group when value.ValueKind == JsonValueKind.Object:
				return value.EnumerateObject().All(property =>
					field.Children.FirstOrDefault(child => string.Equals(child.Name, property.Name, StringComparison.Ordinal)) is { } match
					&& Load(match, property.Value));
			default:
				return false;
		}
	}

	private static JsonObject WriteGroup(SchemaFormField group, ref bool valid)
	{
		JsonObject result = new();

		foreach (SchemaFormField field in group.Children)
		{
			field.Error = null;

			if (field.Kind == SchemaFieldKind.Group)
			{
				bool entered = HasEntry(field);

				if (!entered && (field.ExplicitNull || (field.Required && field.Nullable)))
				{
					result[field.Name] = null;
				}
				else if (entered || field.Required)
				{
					result[field.Name] = WriteGroup(field, ref valid);
				}
				else
				{
					// An optional object left alone is left out, so what it requires is not asked for.
					ClearErrors(field);
				}

				continue;
			}

			if (!HasValue(field))
			{
				if (field.ExplicitNull || (field.Required && field.Nullable))
				{
					result[field.Name] = null;
				}
				else if (field.Required)
				{
					field.Error = REQUIRED;
					valid = false;
				}

				continue;
			}

			field.Error = Check(field);

			if (field.Error is null)
			{
				result[field.Name] = ValueOf(field);
			}
			else
			{
				valid = false;
			}
		}

		return result;
	}

	private static bool HasValue(SchemaFormField field) => field.Kind switch
	{
		SchemaFieldKind.Text => !string.IsNullOrEmpty(field.Text) || field.EmptyText,
		SchemaFieldKind.WholeNumber or SchemaFieldKind.DecimalNumber => !string.IsNullOrWhiteSpace(field.Text),
		SchemaFieldKind.Flag => field.Flag.HasValue,
		SchemaFieldKind.Choice => field.Choice >= 0,
		_ => false,
	};

	private static bool HasEntry(SchemaFormField group)
		=> group.Children.Any(child => child.Kind == SchemaFieldKind.Group
			? child.ExplicitNull || HasEntry(child)
			: child.ExplicitNull || (HasValue(child) && !child.Implicit));

	private static void ClearErrors(SchemaFormField field)
	{
		field.Error = null;

		foreach (SchemaFormField child in field.Children)
		{
			ClearErrors(child);
		}
	}

	private static string? Check(SchemaFormField field) => field.Kind switch
	{
		SchemaFieldKind.Text => CheckText(field, field.Text ?? string.Empty),
		SchemaFieldKind.WholeNumber => WholeNumber().IsMatch(field.Text!.Trim()) ? CheckRange(field, field.Text.Trim()) : "Must be a whole number.",
		SchemaFieldKind.DecimalNumber => AnyNumber().IsMatch(field.Text!.Trim()) ? CheckRange(field, field.Text.Trim()) : "Must be a number.",
		_ => null,
	};

	private static string? CheckText(SchemaFormField field, string text)
	{
		// JSON Schema counts code points, not UTF-16 units.
		int length = text.EnumerateRunes().Count();

		if (length < field.MinLength)
		{
			return string.Create(CultureInfo.InvariantCulture, $"Needs at least {field.MinLength} characters.");
		}

		if (length > field.MaxLength)
		{
			return string.Create(CultureInfo.InvariantCulture, $"Takes at most {field.MaxLength} characters.");
		}

		return field.Pattern is null || Matches(field.Pattern, text) ? null : "Does not match the expected pattern.";
	}

	private static bool Matches(Regex pattern, string text)
	{
		try
		{
			return pattern.IsMatch(text);
		}
		catch (RegexMatchTimeoutException)
		{
			return false;
		}
	}

	private static string? CheckRange(SchemaFormField field, string text)
	{
		if (field.Minimum is null && field.Maximum is null)
		{
			return null;
		}

		if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number))
		{
			return "The number is out of range.";
		}

		if (number < field.Minimum)
		{
			return string.Create(CultureInfo.InvariantCulture, $"Must be at least {field.Minimum}.");
		}

		return number > field.Maximum ? string.Create(CultureInfo.InvariantCulture, $"Must be at most {field.Maximum}.") : null;
	}

	// Numbers and listed values are written as they were typed or declared, so no precision is lost.
	private static JsonNode? ValueOf(SchemaFormField field) => field.Kind switch
	{
		SchemaFieldKind.Text => JsonValue.Create(field.Text ?? string.Empty),
		SchemaFieldKind.WholeNumber or SchemaFieldKind.DecimalNumber => JsonNode.Parse(field.Text!.Trim()),
		SchemaFieldKind.Flag => JsonValue.Create(field.Flag!.Value),
		_ => JsonNode.Parse(field.Choices[field.Choice].GetRawText()),
	};

	[GeneratedRegex(@"^-?(?:0|[1-9][0-9]*)$", RegexOptions.CultureInvariant, 1000)]
	private static partial Regex WholeNumber();

	[GeneratedRegex(@"^-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?$", RegexOptions.CultureInvariant, 1000)]
	private static partial Regex AnyNumber();
}
