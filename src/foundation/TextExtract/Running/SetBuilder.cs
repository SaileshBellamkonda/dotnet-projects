// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Model;

namespace GoldBull.TextExtract.Running;

/// <summary>
/// Validates the templates of a set and computes the joined columns, their descriptions and how the records are joined.
/// </summary>
/// <remarks>
/// <para>
/// A set of two or more templates joins the records of the later templates to those of the first on the key fields, so
/// every template must declare at least one key field and all templates must declare the same key field names, compared
/// ignoring case. The key field order of the first template defines the key tuple. The columns of the set are the fields
/// of the first template followed, for each later template in order, by the fields whose names are not yet present. Each
/// column is described by the template that provides it.
/// </para>
/// </remarks>
internal static class SetBuilder
{
	/// <summary>
	/// Validates the templates and computes the layout of the set.
	/// </summary>
	/// <param name="templates">The templates of the set, at least one.</param>
	/// <param name="sources">
	/// The name of each template, or <see langword="null"/> elements for a set created without names; one element per template.
	/// </param>
	/// <param name="diagnostics">Receives the diagnostics of the validation and, when it passed, the duplicate-column warnings.</param>
	/// <returns>The layout, or <see langword="null"/> when the validation reported an error.</returns>
	internal static SetLayout? Build(TextExtractTemplate[] templates, string?[] sources, List<Diagnostic> diagnostics)
	{
		TextExtractTemplate first = templates[0];
		if (templates.Length == 1)
		{
			return new SetLayout(first.FieldIndex, first.Columns, [], []);
		}

		if (!Validate(templates, sources, diagnostics))
		{
			return null;
		}

		IReadOnlyList<string> firstKeys = first.KeyFieldNames;
		int[] baseKeyIndices = FindKeyIndices(first, firstKeys);
		List<string> columns = [.. first.FieldNames];
		List<ColumnDefinition> definitions = [.. first.Columns];
		HashSet<string> present = new(columns, StringComparer.OrdinalIgnoreCase);
		TemplateJoin[] joins = new TemplateJoin[templates.Length - 1];
		for (int k = 1; k < templates.Length; k++)
		{
			TextExtractTemplate template = templates[k];
			int firstColumn = columns.Count;
			List<int> newColumns = [];
			for (int i = 0; i < template.Fields.Count; i++)
			{
				FieldDefinition field = template.Fields[i];
				if (field.IsKey)
				{
					continue;
				}

				if (present.Add(field.Name))
				{
					columns.Add(field.Name);
					definitions.Add(template.Columns[i] with { TemplateIndex = k });
					newColumns.Add(i);
				}
				else
				{
					diagnostics.Add(DiagnosticFactory.SetDuplicateColumn(field.Name, Label(sources, k), sources[k]));
				}
			}

			joins[k - 1] = new TemplateJoin(FindKeyIndices(template, firstKeys), [.. newColumns], firstColumn);
		}

		if (columns.Count == first.FieldNames.Count)
		{
			return new SetLayout(first.FieldIndex, first.Columns, baseKeyIndices, []);
		}

		return new SetLayout(new FieldNameIndex(columns), Array.AsReadOnly(definitions.ToArray()), baseKeyIndices, joins);
	}

	/// <summary>
	/// Checks that every template declares key fields and that all templates declare the same ones.
	/// </summary>
	/// <param name="templates">The templates of the set, at least two.</param>
	/// <param name="sources">The name of each template, or <see langword="null"/> elements for a set created without names.</param>
	/// <param name="diagnostics">Receives one diagnostic per problem, in template order.</param>
	/// <returns><see langword="true"/> when no problem was found.</returns>
	private static bool Validate(TextExtractTemplate[] templates, string?[] sources, List<Diagnostic> diagnostics)
	{
		IReadOnlyList<string> firstKeys = templates[0].KeyFieldNames;
		HashSet<string> firstKeySet = new(firstKeys, StringComparer.OrdinalIgnoreCase);
		bool valid = true;
		for (int k = 0; k < templates.Length; k++)
		{
			IReadOnlyList<string> keys = templates[k].KeyFieldNames;
			if (keys.Count == 0)
			{
				diagnostics.Add(DiagnosticFactory.SetMissingKey(Label(sources, k), sources[k]));
				valid = false;
			}
			else if (k > 0 && firstKeys.Count > 0 && !firstKeySet.SetEquals(keys))
			{
				diagnostics.Add(DiagnosticFactory.SetKeyMismatch(Label(sources, k), keys, Label(sources, 0), firstKeys, sources[k]));
				valid = false;
			}
		}

		return valid;
	}

	/// <summary>
	/// Finds the positions of the key fields of a template in the key order of the first template.
	/// </summary>
	/// <param name="template">The template to search; it declares the same key names as the first template, ignoring case.</param>
	/// <param name="keyNames">The key field names of the first template in declaration order.</param>
	/// <returns>One position per key name.</returns>
	private static int[] FindKeyIndices(TextExtractTemplate template, IReadOnlyList<string> keyNames)
	{
		Dictionary<string, int> byName = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < template.Fields.Count; i++)
		{
			byName[template.Fields[i].Name] = i;
		}

		int[] indices = new int[keyNames.Count];
		for (int j = 0; j < indices.Length; j++)
		{
			indices[j] = byName[keyNames[j]];
		}

		return indices;
	}

	/// <summary>
	/// Gets the name that a message uses for a template: its name, or its position written <c>#1</c>, <c>#2</c>, ... in an unnamed set.
	/// </summary>
	private static string Label(string?[] sources, int index) =>
		sources[index] ?? "#" + (index + 1).ToString(CultureInfo.InvariantCulture);
}
