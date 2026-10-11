// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Reads the expected records of a fixture (section 11.1 of the TextExtract internals specification): a YAML document with the one key <c>parsed_sample</c>, a sequence of
/// mappings whose values are double-quoted texts or sequences of double-quoted texts (<c>[]</c> for an empty list). The file is read
/// with YamlDotNet's representation model, which keeps a text and a sequence apart, and never by hand.
/// </summary>
internal static class ExpectedRecordsReader
{
	/// <summary>The only key of the document.</summary>
	internal const string ROOT_KEY = "parsed_sample";

	/// <summary>Reads the text of an expected-records file.</summary>
	/// <param name="yaml">The YAML text.</param>
	/// <returns>The expected records in the order of the file; the names are lower-cased.</returns>
	/// <exception cref="InvalidDataException">The document does not have the shape of section 11.1.</exception>
	/// <exception cref="YamlException">The text is not valid YAML.</exception>
	internal static IReadOnlyList<RecordModel> Read(string yaml)
	{
		ArgumentNullException.ThrowIfNull(yaml);
		YamlStream stream = new();
		using StringReader reader = new(yaml);
		stream.Load(reader);
		if (stream.Documents.Count != 1)
		{
			throw new InvalidDataException("Expected one YAML document but found " + Inv(stream.Documents.Count) + ".");
		}

		if (stream.Documents[0].RootNode is not YamlMappingNode root || root.Children.Count != 1)
		{
			throw new InvalidDataException("The document is not a mapping with the one key '" + ROOT_KEY + "'.");
		}

		KeyValuePair<YamlNode, YamlNode> entry = root.Children.First();
		if (entry.Key is not YamlScalarNode { Value: ROOT_KEY })
		{
			throw new InvalidDataException("The one key of the document is not '" + ROOT_KEY + "'.");
		}

		if (entry.Value is not YamlSequenceNode sequence)
		{
			throw new InvalidDataException("The value of '" + ROOT_KEY + "' is not a sequence.");
		}

		List<RecordModel> records = new(sequence.Children.Count);
		for (int i = 0; i < sequence.Children.Count; i++)
		{
			records.Add(ReadRecord(sequence.Children[i], i + 1));
		}

		return records;
	}

	private static RecordModel ReadRecord(YamlNode node, int number)
	{
		if (node is not YamlMappingNode mapping)
		{
			throw new InvalidDataException("Record " + Inv(number) + " is not a mapping.");
		}

		List<KeyValuePair<string, FieldValue>> cells = new(mapping.Children.Count);
		foreach (KeyValuePair<YamlNode, YamlNode> pair in mapping.Children)
		{
			if (pair.Key is not YamlScalarNode { Value: not null } key)
			{
				throw new InvalidDataException("Record " + Inv(number) + " has a key that is not a text.");
			}

			cells.Add(new KeyValuePair<string, FieldValue>(key.Value, ReadValue(pair.Value, number, key.Value)));
		}

		try
		{
			return RecordModel.Create(cells);
		}
		catch (ArgumentException exception)
		{
			throw new InvalidDataException("Record " + Inv(number) + ": " + exception.Message, exception);
		}
	}

	private static FieldValue ReadValue(YamlNode node, int number, string key)
	{
		switch (node)
		{
			case YamlScalarNode scalar:
				return FieldValue.FromText(ReadText(scalar, number, key));
			case YamlSequenceNode sequence:
				List<string> items = new(sequence.Children.Count);
				foreach (YamlNode item in sequence.Children)
				{
					items.Add(item is YamlScalarNode itemScalar
						? ReadText(itemScalar, number, key)
						: throw new InvalidDataException("Record " + Inv(number) + ", key '" + key + "': a list item is not a text."));
				}

				return FieldValue.FromItems(items);
			default:
				throw new InvalidDataException("Record " + Inv(number) + ", key '" + key + "': the value is neither a text nor a list.");
		}
	}

	private static string ReadText(YamlScalarNode scalar, int number, string key)
	{
		if (scalar.Style != ScalarStyle.DoubleQuoted || scalar.Value is null)
		{
			throw new InvalidDataException("Record " + Inv(number) + ", key '" + key + "': a value is not a double-quoted text.");
		}

		return scalar.Value;
	}
}
