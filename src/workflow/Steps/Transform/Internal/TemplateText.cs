// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Transform.Internal;

/// <summary>Fills the <c>{{ expression }}</c> placeholders of a template. Nothing else in a template has a meaning.</summary>
internal static class TemplateText
{
	// Bounds what is parsed and kept; the work of the evaluations is bounded by the one session that they share
	private const int MAX_EXPRESSIONS = 1_000;

	/// <summary>Puts the values of the expressions into a template.</summary>
	/// <param name="template">The template.</param>
	/// <param name="data">The value that the expressions read.</param>
	/// <param name="escaping">How the values are escaped.</param>
	/// <param name="engine">The engine that evaluates the expressions.</param>
	/// <param name="maxBytes">The largest result in UTF-8 bytes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the filling.</param>
	/// <returns>The filled text.</returns>
	/// <exception cref="StepFailureException">A placeholder is not closed or its expression cannot be used, or a limit is passed.</exception>
	public static string Fill(
		string template,
		JsonElement data,
		TemplateEscaping escaping,
		IJmesPathEngine engine,
		int maxBytes,
		CancellationToken cancellationToken)
	{
		if (!Enum.IsDefined(escaping))
		{
			throw Refusal.Because("The escaping is not one that the Transform steps know.");
		}

		StringBuilder text = new();
		long size = 0;
		JmesPathEvaluationSession session = new(data);

		// Every value kept here has been added to the text, so together they are no larger than the result may be
		Dictionary<string, string> values = new(StringComparer.Ordinal);
		int position = 0;
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();
			int open = template.IndexOf("{{", position, StringComparison.Ordinal);
			Append(template.AsSpan(position, (open < 0 ? template.Length : open) - position));
			if (open < 0)
			{
				return text.ToString();
			}

			int close = Close(template, open + 2);
			if (close < 0)
			{
				throw Refusal.Because($"The placeholder at character {open + 1} is not closed.");
			}

			string expression = template[(open + 2)..close].Trim();
			if (!values.TryGetValue(expression, out string? value))
			{
				if (values.Count == MAX_EXPRESSIONS)
				{
					throw Refusal.Because($"The template holds more than {MAX_EXPRESSIONS} different placeholders.");
				}

				value = Escape(Evaluate(engine, expression, session, maxBytes - size), escaping);
				values.Add(expression, value);
			}

			Append(value);
			position = close + 2;
		}

		void Append(ReadOnlySpan<char> part)
		{
			size += Encoding.UTF8.GetByteCount(part);
			if (size > maxBytes)
			{
				throw TooLarge();
			}

			_ = text.Append(part);
		}
	}

	// The braces that close the placeholder: not those inside a quoted string or a literal, nor those of a multiselect hash
	private static int Close(string template, int start)
	{
		int depth = 0;
		char quote = '\0';
		for (int index = start; index < template.Length; index++)
		{
			char character = template[index];
			if (quote != '\0')
			{
				if (character == '\\')
				{
					index++;
				}
				else if (character == quote)
				{
					quote = '\0';
				}
			}
			else if (character is '\'' or '"' or '`')
			{
				quote = character;
			}
			else if (character == '{')
			{
				depth++;
			}
			else if (character == '}')
			{
				if (depth > 0)
				{
					depth--;
				}
				else if (index + 1 < template.Length && template[index + 1] == '}')
				{
					return index;
				}
			}
		}

		return -1;
	}

	// Refused before it is escaped, which only makes it longer
	private static string Evaluate(IJmesPathEngine engine, string expression, JmesPathEvaluationSession session, long room)
	{
		JsonNode? value;
		try
		{
			value = session.Evaluate(engine.Parse(expression));
		}
		catch (JmesPathException exception)
		{
			throw Refusal.Unusable(exception);
		}

		if (value is null)
		{
			return string.Empty;
		}

		if (value.GetValueKind() == JsonValueKind.String)
		{
			string text = value.ToString();
			return text.Length <= room ? text : throw TooLarge();
		}

		using MemoryStream buffer = new();
		using CappedStream capped = new(buffer, Math.Max(room, 0), leaveOpen: true);
		try
		{
			JsonText.Write(capped, value, indented: false);
		}
		catch (IOException) when (capped.LimitExceeded)
		{
			throw TooLarge();
		}

		return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
	}

	private static string Escape(string value, TemplateEscaping escaping)
		=> escaping switch
		{
			TemplateEscaping.Html => WebUtility.HtmlEncode(value),
			TemplateEscaping.Json => JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).Value,
			TemplateEscaping.Url => Uri.EscapeDataString(value),
			_ => value,
		};

	private static StepFailureException TooLarge() => Refusal.Because("The filled template is larger than the output limit.");
}
