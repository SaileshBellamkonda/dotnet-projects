// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.CodeTools.Logging;

internal static partial class LogClassEmitter
{
	private static void EmitState(CodeWriter writer, LogMethodModel method, string stateType, List<LogParameterSpec> arguments, StateShape shape)
	{
		WriteCodeAttributes(writer);
		writer.Line("private readonly struct " + stateType + " : global::System.Collections.Generic.IReadOnlyList<" + PROPERTY + ">");
		writer.Open();

		// The leading double underscore cannot collide with an argument field: parameter names may not start with one, so
		// the argument fields are always "_" followed by a name that does not start with "_".
		if (shape.UsesSlot)
		{
			writer.Line("private readonly int __slot;");
		}

		if (shape.UsesFormat)
		{
			writer.Line("private readonly global::System.IFormatProvider __formatProvider;");
		}

		foreach (LogParameterSpec argument in arguments)
		{
			writer.Line("private readonly " + FieldType(argument) + " " + Field(argument) + ";");
		}

		writer.Line();
		writer.Line("public " + stateType + "(" + string.Join(", ", shape.LeadingParameters.Concat(arguments.Select(argument => FieldType(argument) + " " + argument.CodeName))) + ")");
		writer.Open();

		if (shape.UsesSlot)
		{
			writer.Line("this.__slot = __slot;");
		}

		if (shape.UsesFormat)
		{
			writer.Line("this.__formatProvider = __formatProvider;");
		}

		foreach (LogParameterSpec argument in arguments)
		{
			writer.Line(Field(argument) + " = " + argument.CodeName + ";");
		}

		writer.Close();
		writer.Line();
		writer.Line("public static readonly global::System.Func<" + stateType + ", global::System.Exception?, string> Format = (state, _) => state.ToString();");
		writer.Line();

		EmitToString(writer, method, arguments, shape);
		writer.Line();
		EmitProperties(writer, method, arguments);

		writer.Close();
		writer.Line();
	}

	private static void EmitToString(CodeWriter writer, LogMethodModel method, List<LogParameterSpec> arguments, StateShape shape)
	{
		writer.Line("public override string ToString()");
		writer.Open();

		// Group the slots that render the same template, so each distinct rendering is written once.
		List<(MessageTemplate Template, List<int> Slots)> groups = [];

		for (int slot = 0; slot < method.Variants.Length; slot++)
		{
			MessageTemplate template = method.Variants[slot].Template;
			(MessageTemplate Template, List<int> Slots) group = groups.FirstOrDefault(candidate => candidate.Template.Equals(template));

			if (group.Slots is null)
			{
				groups.Add((template, [slot]));
			}
			else
			{
				group.Slots.Add(slot);
			}
		}

		if (groups.Count == 1)
		{
			EmitRendering(writer, groups[0].Template, arguments, shape);
		}
		else
		{
			writer.Line("switch (__slot)");
			writer.Open();

			foreach ((MessageTemplate template, List<int> slots) in groups)
			{
				foreach (int slot in slots)
				{
					writer.Line("case " + slot.ToString(CultureInfo.InvariantCulture) + ":");
				}

				if (slots.Contains(0))
				{
					writer.Line("default:");
				}

				writer.Open();
				EmitRendering(writer, template, arguments, shape);
				writer.Close();
			}

			writer.Close();
		}

		writer.Close();
	}

	private static void EmitRendering(CodeWriter writer, MessageTemplate template, List<LogParameterSpec> arguments, StateShape shape)
	{
		writer.Line(HANDLER + " handler = new " + HANDLER + "("
			+ template.LiteralLength.ToString(CultureInfo.InvariantCulture) + ", "
			+ template.HoleCount.ToString(CultureInfo.InvariantCulture) + ", " + (shape.UsesFormat ? "__formatProvider" : "null") + ");");

		foreach (TemplateSegment segment in template.Segments)
		{
			if (segment.Literal is not null)
			{
				writer.Line("handler.AppendLiteral(" + Literal(segment.Literal) + ");");
				continue;
			}

			LogParameterSpec? argument = arguments.FirstOrDefault(candidate => LogMethodParser.Matches(segment.Hole!, candidate));

			if (argument is null)
			{
				writer.Line("handler.AppendLiteral(" + Literal("{" + segment.Hole!.Name + "}") + ");");
				continue;
			}

			EmitHole(writer, segment.Hole!, argument);
		}

		writer.Line("return handler.ToStringAndClear();");
	}

	private static void EmitHole(CodeWriter writer, TemplateHole hole, LogParameterSpec argument)
	{
		string field = Field(argument);
		string alignment = hole.Alignment is int value ? value.ToString(CultureInfo.InvariantCulture) : string.Empty;

		if (argument.IsEnumerable && argument.Classification is null)
		{
			writer.Line(VALUE_FORMATTER + ".AppendEnumerable(ref handler, " + field + ");");
			return;
		}

		bool classified = argument.Classification is not null;
		string? format = classified ? null : hole.Format;
		string append = Append(field, alignment, format);
		string nullAppend = "handler.AppendFormatted(" + Literal(NULL_TEXT) + (alignment.Length > 0 ? ", " + alignment : string.Empty) + ");";

		switch (classified ? NullKind.Reference : argument.Nullability)
		{
			case NullKind.Never:
				writer.Line(append);
				break;
			case NullKind.NullableValue:
				writer.Line("if (" + field + ".HasValue)");
				writer.Open();
				writer.Line(Append(field + ".Value", alignment, format));
				writer.Close();
				writer.Line("else");
				writer.Open();
				writer.Line(nullAppend);
				writer.Close();
				break;
			default:
				writer.Line("if (" + field + " == null)");
				writer.Open();
				writer.Line(nullAppend);
				writer.Close();
				writer.Line("else");
				writer.Open();
				writer.Line(append);
				writer.Close();
				break;
		}
	}

	private static string Append(string expression, string alignment, string? format)
	{
		List<string> arguments = [expression];

		if (alignment.Length > 0)
		{
			arguments.Add(alignment);
		}

		if (format is not null)
		{
			arguments.Add(Literal(format));
		}

		return "handler.AppendFormatted(" + string.Join(", ", arguments) + ");";
	}

	private static void EmitProperties(CodeWriter writer, LogMethodModel method, List<LogParameterSpec> arguments)
	{
		Dictionary<string, string> spellings = new(StringComparer.OrdinalIgnoreCase);

		foreach (TemplateHole hole in method.Spec.Template.Holes)
		{
			if (!spellings.ContainsKey(hole.Name))
			{
				spellings[hole.Name] = hole.Name;
			}
		}

		string KeyOf(LogParameterSpec argument)
		{
			string bare = argument.CodeName.TrimStart('@');

			return spellings.TryGetValue(bare, out string? spelling) ? spelling : bare;
		}

		writer.Line("public int Count => " + (arguments.Count + 1).ToString(CultureInfo.InvariantCulture) + ";");
		writer.Line();
		writer.Line("public " + PROPERTY + " this[int index]");
		writer.Open();
		writer.Line("get");
		writer.Open();
		writer.Line("switch (index)");
		writer.Open();

		for (int i = 0; i < arguments.Count; i++)
		{
			writer.Line("case " + i.ToString(CultureInfo.InvariantCulture) + ": return new " + PROPERTY + "(" + Literal(KeyOf(arguments[i])) + ", " + Field(arguments[i]) + ");");
		}

		writer.Line("case " + arguments.Count.ToString(CultureInfo.InvariantCulture) + ": return new " + PROPERTY + "(\"{OriginalFormat}\", OriginalFormat);");
		writer.Line("default: throw new global::System.IndexOutOfRangeException();");
		writer.Close();
		writer.Close();
		writer.Close();
		writer.Line();

		EmitOriginalFormat(writer, method);
		writer.Line();
		writer.Line("public global::System.Collections.Generic.IEnumerator<" + PROPERTY + "> GetEnumerator()");
		writer.Open();
		writer.Line("for (int i = 0; i < Count; i++)");
		writer.Open();
		writer.Line("yield return this[i];");
		writer.Close();
		writer.Close();
		writer.Line();
		writer.Line("global::System.Collections.IEnumerator global::System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();");
	}

	private static void EmitOriginalFormat(CodeWriter writer, LogMethodModel method)
	{
		List<(string Text, List<int> Slots)> groups = [];

		for (int slot = 0; slot < method.Variants.Length; slot++)
		{
			string text = method.Variants[slot].OriginalFormat;
			(string Text, List<int> Slots) group = groups.FirstOrDefault(candidate => string.Equals(candidate.Text, text, StringComparison.Ordinal));

			if (group.Slots is null)
			{
				groups.Add((text, [slot]));
			}
			else
			{
				group.Slots.Add(slot);
			}
		}

		if (groups.Count == 1)
		{
			writer.Line("private string OriginalFormat => " + Literal(groups[0].Text) + ";");
			return;
		}

		writer.Line("private string OriginalFormat");
		writer.Open();
		writer.Line("get");
		writer.Open();
		writer.Line("switch (__slot)");
		writer.Open();

		foreach ((string text, List<int> slots) in groups)
		{
			foreach (int slot in slots)
			{
				writer.Line("case " + slot.ToString(CultureInfo.InvariantCulture) + ":");
			}

			if (slots.Contains(0))
			{
				writer.Line("default:");
			}

			writer.Line("    return " + Literal(text) + ";");
		}

		writer.Close();
		writer.Close();
		writer.Close();
	}
}
