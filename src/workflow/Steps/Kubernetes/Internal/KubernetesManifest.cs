// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json.Nodes;

using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>Reads a manifest in YAML or JSON into the objects that are judged and then sent, so that nothing else reaches the server.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class KubernetesManifest
{
	private const int LONGEST = 1024 * 1024;
	private const int MOST_DEPTH = 64;

	// Aliases repeat nodes, so what counts is what comes out, not what was written
	private const int MOST_NODES = 100_000;
	private const int MOST_TEXT = 2 * LONGEST;

	public static IReadOnlyList<JsonObject> Read(string? manifest)
	{
		if (string.IsNullOrWhiteSpace(manifest) || manifest.Length > LONGEST)
		{
			throw KubernetesRefusal.Of("The manifest is empty or longer than 1 MiB.");
		}

		try
		{
			YamlStream stream = [];
			using StringReader reader = new(manifest);
			stream.Load(reader);

			List<JsonObject> objects = [];
			(int Nodes, long Characters) seen = default;
			foreach (YamlDocument document in stream.Documents)
			{
				switch (Convert(document.RootNode, depth: 0, ref seen))
				{
					case JsonObject item:
						objects.Add(item);
						break;
					case null:
						break;
					default:
						throw KubernetesRefusal.Of("Each document of the manifest has to be one object.");
				}
			}

			return objects.Count > 0 ? objects : throw KubernetesRefusal.Of("The manifest holds no object.");
		}
		catch (YamlException exception)
		{
			// Its message can quote the manifest
			throw KubernetesRefusal.Of(string.Create(CultureInfo.InvariantCulture, $"The manifest cannot be read, line {exception.Start.Line}."));
		}
		catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
		{
			// The parser throws these on some texts too
			throw KubernetesRefusal.Of("The manifest cannot be read.");
		}
	}

	private static JsonNode? Convert(YamlNode node, int depth, ref (int Nodes, long Characters) seen)
	{
		seen.Characters += node is YamlScalarNode text ? text.Value?.Length ?? 0 : 0;
		if (depth > MOST_DEPTH || ++seen.Nodes > MOST_NODES || seen.Characters > MOST_TEXT)
		{
			throw KubernetesRefusal.Of("The manifest is nested too deep or too large.");
		}

		switch (node)
		{
			case YamlMappingNode mapping:
				JsonObject item = [];
				foreach ((YamlNode key, YamlNode value) in mapping.Children)
				{
					if (key is not YamlScalarNode { Value: { } name } || name == "<<" || item.ContainsKey(name))
					{
						throw KubernetesRefusal.Of("The manifest has a key that is not a single text, or a merge key.");
					}

					seen.Characters += name.Length;
					item.Add(name, Convert(value, depth + 1, ref seen));
				}

				return item;
			case YamlSequenceNode sequence:
				JsonArray list = [];
				foreach (YamlNode entry in sequence.Children)
				{
					list.Add(Convert(entry, depth + 1, ref seen));
				}

				return list;
			case YamlScalarNode scalar:
				return Scalar(scalar);
			default:
				throw KubernetesRefusal.Of("The manifest cannot be read.");
		}
	}

	// As Kubernetes reads YAML: only a plain scalar is anything but a text, and a leading zero means an octal number, as in a file mode
	private static JsonValue? Scalar(YamlScalarNode scalar)
	{
		string text = scalar.Value ?? string.Empty;
		if (scalar.Style != ScalarStyle.Plain)
		{
			return JsonValue.Create(text);
		}

		switch (text)
		{
			case "" or "~" or "null" or "Null" or "NULL":
				return null;
			case "true" or "True" or "TRUE":
				return JsonValue.Create(true);
			case "false" or "False" or "FALSE":
				return JsonValue.Create(false);
			default:
				break;
		}

		if (text.Length > 1 && text[0] == '0' && text.AsSpan(1).IndexOfAnyExceptInRange('0', '7') < 0 && text.Length <= 20)
		{
			return JsonValue.Create(System.Convert.ToInt64(text, 8));
		}

		if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole))
		{
			return JsonValue.Create(whole);
		}

		return text.All(static character => char.IsAsciiDigit(character) || character is '.' or '-' or '+' or 'e' or 'E')
			&& double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)
			? JsonValue.Create(number)
			: JsonValue.Create(text);
	}
}
