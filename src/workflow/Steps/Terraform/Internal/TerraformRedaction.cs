// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Terraform.Internal;

/// <summary>Takes the secret variables of a workspace out of the text the program wrote.</summary>
internal sealed class TerraformRedaction
{
	private const string REDACTED = "[redacted]";

	// Lines shorter than this of a secret with several lines would take ordinary words out
	private const int MIN_LINE_LENGTH = 8;

	private readonly string[] _forms;

	/// <summary>Initializes a new instance of the <see cref="TerraformRedaction"/> class.</summary>
	/// <param name="secrets">The secret values.</param>
	public TerraformRedaction(IEnumerable<string> secrets)
	{
		HashSet<string> forms = new(StringComparer.Ordinal);
		foreach (string secret in secrets)
		{
			string unix = secret.Replace("\r\n", "\n", StringComparison.Ordinal);
			foreach (string form in (string[])[secret, secret.Trim(), unix])
			{
				// As it is, and as a JSON or configuration text quotes it
				_ = forms.Add(form);
				_ = forms.Add(JsonEncodedText.Encode(form).ToString());
				_ = forms.Add(JsonEncodedText.Encode(form, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString());
			}

			foreach (string line in unix.Split('\n').Select(static line => line.Trim()).Where(static line => line.Length >= MIN_LINE_LENGTH))
			{
				_ = forms.Add(line);
			}
		}

		// The longest first, so that no form is left half taken out
		_forms = [.. forms.Where(static form => !string.IsNullOrWhiteSpace(form)).OrderByDescending(static form => form.Length)];
	}

	/// <summary>Redacts a text.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text without the secrets.</returns>
	public string Apply(string text)
	{
		foreach (string form in _forms)
		{
			text = text.Replace(form, REDACTED, StringComparison.Ordinal);
		}

		return text;
	}

	/// <summary>Redacts a text first and cuts it afterwards, keeping its end.</summary>
	/// <param name="text">The text.</param>
	/// <param name="incomplete">Whether the end of the text is missing, so that it can hold part of a secret.</param>
	/// <param name="maxLength">The cap.</param>
	/// <returns>The text and whether it was cut.</returns>
	public (string Text, bool Cut) ApplyAndCut(string text, bool incomplete, int maxLength)
	{
		int length = text.Length;
		text = Apply(text);
		if (incomplete)
		{
			int longest = _forms.Length == 0 ? 0 : _forms[0].Length;
			text = text[..Math.Max(0, text.Length - longest - Math.Max(0, text.Length - length))];
		}

		if (text.Length <= maxLength)
		{
			return (text, incomplete);
		}

		int start = text.Length - maxLength;
		return (text[(char.IsLowSurrogate(text[start]) ? start + 1 : start)..], true);
	}

	/// <summary>Writes a JSON value with every text and property name redacted, and a number that holds a secret replaced.</summary>
	/// <param name="writer">The writer.</param>
	/// <param name="value">The value.</param>
	public void Write(Utf8JsonWriter writer, JsonElement value)
	{
		switch (value.ValueKind)
		{
			case JsonValueKind.Object:
				writer.WriteStartObject();
				foreach (JsonProperty property in value.EnumerateObject())
				{
					writer.WritePropertyName(Apply(property.Name));
					Write(writer, property.Value);
				}

				writer.WriteEndObject();
				break;
			case JsonValueKind.Array:
				writer.WriteStartArray();
				foreach (JsonElement item in value.EnumerateArray())
				{
					Write(writer, item);
				}

				writer.WriteEndArray();
				break;
			case JsonValueKind.String:
				writer.WriteStringValue(Apply(value.GetString()!));
				break;
			case JsonValueKind.Number when Apply(value.GetRawText()) != value.GetRawText():
				writer.WriteStringValue(REDACTED);
				break;
			default:
				value.WriteTo(writer);
				break;
		}
	}
}
