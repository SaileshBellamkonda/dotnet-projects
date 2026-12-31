// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Terraform.Internal;

/// <summary>Takes the secret variables of a workspace out of the text the program wrote.</summary>
internal sealed class TerraformRedaction
{
	private const string REDACTED = "[redacted]";

	private readonly SecretScrubber _scrubber;

	/// <summary>Initializes a new instance of the <see cref="TerraformRedaction"/> class.</summary>
	/// <param name="secrets">The secret values.</param>
	public TerraformRedaction(IEnumerable<string> secrets) => _scrubber = new SecretScrubber(secrets);

	/// <summary>Redacts a text.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text without the secrets.</returns>
	public string Apply(string text) => _scrubber.Apply(text);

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
			text = text[..Math.Max(0, text.Length - _scrubber.LongestLength - Math.Max(0, text.Length - length))];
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
