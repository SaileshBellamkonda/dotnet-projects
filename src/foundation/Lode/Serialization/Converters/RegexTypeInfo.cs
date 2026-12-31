// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Serialization.Converters;

/// <summary>
/// The metadata of <see cref="Regex"/>: its pattern as a String, or a map of the pattern and the options. Every limit on
/// patterns is checked before a <see cref="Regex"/> is built.
/// </summary>
internal sealed class RegexTypeInfo : LodeTypeInfo<Regex>
{
	// The names are written out, so that nothing asks the enum for them at run time.
	private static readonly (string Name, RegexOptions Value)[] _options =
	[
		("IgnoreCase", RegexOptions.IgnoreCase),
		("Multiline", RegexOptions.Multiline),
		("ExplicitCapture", RegexOptions.ExplicitCapture),
		("Compiled", RegexOptions.Compiled),
		("Singleline", RegexOptions.Singleline),
		("IgnorePatternWhitespace", RegexOptions.IgnorePatternWhitespace),
		("RightToLeft", RegexOptions.RightToLeft),
		("ECMAScript", RegexOptions.ECMAScript),
		("CultureInvariant", RegexOptions.CultureInvariant),
		("NonBacktracking", RegexOptions.NonBacktracking),
	];

	/// <inheritdoc/>
	internal override LodeNode Write(LodeNodeWriter writer, object value, int depth)
	{
		Regex regex = (Regex)value;
		LodeString pattern = new(regex.ToString());
		if (regex.Options == RegexOptions.None)
		{
			return pattern;
		}

		writer.Enter(depth);
		writer.Enter(depth + 1);
		LodeList options = new([.. _options.Where(o => regex.Options.HasFlag(o.Value)).Select(o => new LodeString(o.Name))]);
		return new LodeMap([new("pattern", pattern), new("options", options)]);
	}

	/// <inheritdoc/>
	private protected override bool TryBindValue(LodeBinder binder, LodeNode node, out object? value)
	{
		value = null;
		if (node is LodeString text)
		{
			return TryBuild(binder, text, RegexOptions.None, out value);
		}

		if (node is not LodeMap map)
		{
			return binder.DoesNotFit(node, Type);
		}

		bool succeeded = true;
		LodeNode? pattern = null;
		RegexOptions options = RegexOptions.None;
		for (int entry = 0; entry < map.Entries.Count && !binder.Full; entry++)
		{
			(string key, LodeNode child) = map.Entries[entry];
			if (string.Equals(key, "pattern", StringComparison.Ordinal))
			{
				pattern = child;
			}
			else if (string.Equals(key, "options", StringComparison.Ordinal))
			{
				binder.Push(key);
				succeeded &= TryReadOptions(binder, child, ref options);
				binder.Pop();
			}
			else
			{
				succeeded = binder.FailKey(DiagnosticCodes.GBLD0506, map, entry, key);
			}
		}

		if (pattern is null)
		{
			return binder.Fail(DiagnosticCodes.GBLD0505, map, "pattern");
		}

		binder.Push("pattern");
		succeeded = pattern is LodeString written
			? succeeded && TryBuild(binder, written, options, out value)
			: binder.DoesNotFit(pattern, Type);
		binder.Pop();
		return succeeded;
	}

	private static bool TryReadOptions(LodeBinder binder, LodeNode node, ref RegexOptions options)
	{
		if (node is not LodeList list)
		{
			return binder.DoesNotFit(node, typeof(RegexOptions));
		}

		bool succeeded = true;
		for (int index = 0; index < list.Items.Count && !binder.Full; index++)
		{
			(string Name, RegexOptions Value) found = list.Items[index] is LodeString name
				? _options.FirstOrDefault(o => string.Equals(o.Name, name.Value, StringComparison.Ordinal))
				: default;
			if (found.Name is null)
			{
				binder.Push(index);
				succeeded = binder.DoesNotFit(list.Items[index], typeof(RegexOptions));
				binder.Pop();
			}

			options |= found.Value;
		}

		return succeeded;
	}

	private static bool TryBuild(LodeBinder binder, LodeString pattern, RegexOptions options, out object? value)
	{
		value = null;

		// Compiled would let a document make the program generate code, so its name is read and not applied.
		options &= ~RegexOptions.Compiled;
		LodeLimits limits = binder.Limits;
		if (Encoding.UTF8.GetByteCount(pattern.Value) > limits.MaxPatternBytes)
		{
			return binder.Fail(DiagnosticCodes.GBLD0022, pattern, DiagnosticFactory.Text(limits.MaxPatternBytes));
		}

		if (PatternSize.Measure(pattern.Value, options.HasFlag(RegexOptions.IgnorePatternWhitespace), limits.MaxPatternSize) > limits.MaxPatternSize)
		{
			return binder.Fail(DiagnosticCodes.GBLD0026, pattern, DiagnosticFactory.Text(limits.MaxPatternSize));
		}

		if (!binder.TryCountPattern(pattern.Value, (int)options))
		{
			return binder.Fail(DiagnosticCodes.GBLD0027, pattern, DiagnosticFactory.Text(limits.MaxPatterns));
		}

		try
		{
			value = new Regex(pattern.Value, options, binder.RegexMatchTimeout);
			return true;
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
		{
			return binder.Fail(DiagnosticCodes.GBLD0412, pattern, pattern.Value);
		}
	}
}
