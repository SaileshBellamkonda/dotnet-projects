// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The secrets that the body of a request holds, which a device can echo: the values that the payload redactor of the protocol hides.
/// </summary>
/// <remarks>
/// There are at most <see cref="MAX_SECRETS"/> values of at most <see cref="MAX_SECRET_CHARS"/> characters together. A request that holds more is not searched to its end: the texts of the device
/// are dropped, which costs a diagnostic and nothing else, where masking them would cost time that a hostile device chooses.
/// </remarks>
internal static class RestConfRequestSecrets
{
	/// <summary>The most values that are searched for in a text of the device.</summary>
	internal const int MAX_SECRETS = 256;

	/// <summary>The most characters of all the values together.</summary>
	internal const int MAX_SECRET_CHARS = 64 * 1024;

	// A value that the masker would not hide anyway.
	private const int MIN_SECRET = 3;

	/// <summary>Finds the secret values of a body.</summary>
	/// <param name="body">The body as it is sent.</param>
	/// <param name="contentType">The <c>Content-Type</c> of the request.</param>
	/// <param name="redactor">The redactor of the protocol.</param>
	/// <param name="pathSecrets">The key values of the secret lists that the request names, which a device can echo as well, or <see langword="null"/> for none.</param>
	/// <returns>The values; every value of the body when the redactor withholds it or returns what cannot be compared; <see langword="null"/> when there are more than the bounds allow.</returns>
	internal static IReadOnlyList<string>? Of(ReadOnlyMemory<byte> body, string? contentType, IPayloadRedactor redactor, IReadOnlyList<string>? pathSecrets = null)
	{
		Found secrets = new();
		foreach (string value in pathSecrets ?? [])
		{
			secrets.Add(value);
		}

		if (body.IsEmpty)
		{
			return secrets.Over ? null : secrets.Values;
		}

		string content = Encoding.UTF8.GetString(body.Span);
		bool xml = contentType?.Contains("xml", StringComparison.OrdinalIgnoreCase) == true;
		OperationPayload redacted = redactor.Redact(
			new OperationPayload(xml ? PayloadFormat.Xml : PayloadFormat.Json, content), new PayloadRedactionContext(RestConfOptions.PROTOCOL_KEY, "restconf.error", IsRequest: true));

		// Every value of a body that the redactor withholds counts, and a body that large holds more than is kept.
		if (redacted.IsWithheld && content.Length > MAX_SECRET_CHARS)
		{
			return null;
		}

		try
		{
			if (xml)
			{
				Compare(XElement.Parse(content), redacted.IsWithheld ? null : XElement.Parse(redacted.Content), secrets);
			}
			else
			{
				using JsonDocument original = JsonDocument.Parse(content);
				using JsonDocument? hidden = redacted.IsWithheld ? null : JsonDocument.Parse(redacted.Content);
				Compare(original.RootElement, hidden?.RootElement, secrets);
			}
		}
		catch (Exception ex) when (ex is JsonException or XmlException)
		{
			// The bodies were checked before they were sent, so only what the redactor returned can fail here.
			secrets.Add(content);
		}

		return secrets.Over ? null : secrets.Values;
	}

	// A value that the redacted form does not hold in its place is a secret.
	private static void Compare(JsonElement original, JsonElement? redacted, Found secrets)
	{
		if (secrets.Over)
		{
			return;
		}

		if (original.ValueKind == JsonValueKind.Object)
		{
			foreach (JsonProperty member in original.EnumerateObject())
			{
				Compare(member.Value, redacted is { ValueKind: JsonValueKind.Object } other && other.TryGetProperty(member.Name, out JsonElement found) ? found : null, secrets);
			}
		}
		else if (original.ValueKind == JsonValueKind.Array)
		{
			int index = 0;
			foreach (JsonElement item in original.EnumerateArray())
			{
				Compare(item, redacted is { ValueKind: JsonValueKind.Array } other && index < other.GetArrayLength() ? other[index] : null, secrets);
				index++;
			}
		}
		else if (original.ValueKind is JsonValueKind.String or JsonValueKind.Number)
		{
			string value = original.ToString();
			if (redacted is not { } other || other.ToString() != value)
			{
				secrets.Add(value);
			}
		}
	}

	private static void Compare(XElement original, XElement? redacted, Found secrets)
	{
		if (secrets.Over)
		{
			return;
		}

		foreach (XAttribute attribute in original.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
		{
			if (redacted?.Attribute(attribute.Name)?.Value != attribute.Value)
			{
				secrets.Add(attribute.Value);
			}
		}

		if (!original.HasElements)
		{
			if (original.Value.Length > 0 && redacted?.Value != original.Value)
			{
				secrets.Add(original.Value);
			}

			return;
		}

		using IEnumerator<XElement>? others = redacted?.Elements().GetEnumerator();
		foreach (XElement child in original.Elements())
		{
			Compare(child, others?.MoveNext() == true ? others.Current : null, secrets);
		}
	}

	private sealed class Found
	{
		private int _chars;

		internal List<string> Values { get; } = [];

		internal bool Over { get; private set; }

		internal void Add(string value)
		{
			if (value.Length < MIN_SECRET || Over)
			{
				return;
			}

			_chars += value.Length;
			if (Values.Count == MAX_SECRETS || _chars > MAX_SECRET_CHARS)
			{
				Over = true;
				return;
			}

			Values.Add(value);
		}
	}
}
