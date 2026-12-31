// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;
using GoldBull.Lode.Writing;

namespace GoldBull.Lode.Expressions;

/// <content>The standard functions and the text of values.</content>
internal sealed partial class Evaluator
{
	private static readonly FrozenSet<string> _standardFunctions = FrozenSet.ToFrozenSet(
		["len", "keys", "merge", "join", "split", "lower", "upper", "trim", "string"],
		StringComparer.Ordinal);

	/// <summary>Says whether a name is that of a standard function.</summary>
	/// <param name="name">The name.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	public static bool IsStandardFunction(string name)
		=> _standardFunctions.Contains(name);

	private LodeNode CallStandard(Scope scope, CallNode call, List<LodeNode> arguments)
		=> (call.Name, arguments) switch
		{
			("len", [LodeString text]) => new LodeInteger(Scalars(text.Value)),
			("len", [LodeBytes bytes]) => new LodeInteger(bytes.Value.Length),
			("len", [LodeList list]) => new LodeInteger(list.Items.Count),
			("len", [LodeMap map]) => new LodeInteger(map.Entries.Count),
			("keys", [LodeMap map]) => Keys(scope, call.At, map),
			("merge", [LodeMap, ..]) when arguments.TrueForAll(static argument => argument is LodeMap) => Merge(scope, call.At, arguments),
			("join", [LodeList list, LodeString separator]) when list.Items.All(static item => item is LodeString)
				=> Join(scope, call.At, [.. list.Items.Select(static item => ((LodeString)item).Value)], separator.Value),
			("split", [LodeString text, LodeString { Value.Length: > 0 } separator]) => Split(scope, call.At, text.Value, separator.Value),
			("lower", [LodeString text]) => Create(scope, call.At, ChangeCase(text.Value, upper: false)),
			("upper", [LodeString text]) => Create(scope, call.At, ChangeCase(text.Value, upper: true)),
			("trim", [LodeString text]) => Create(scope, call.At, text.Value.Trim(' ', '\t', '\r', '\n')),
			("string", [var value]) when TextOf(value) is { } written => Create(scope, call.At, written),
			_ => throw Error(scope, DiagnosticCodes.GBLD0406, call.At, call.Name),
		};

	private static int Scalars(string text)
		=> text.EnumerateRunes().Count();

	private LodeList Keys(Scope scope, TextPosition at, LodeMap map)
	{
		Count(scope, map.Entries.Count, at);
		return new LodeList([.. map.Entries.Select(static entry => new LodeString(entry.Key))]);
	}

	private LodeMap Merge(Scope scope, TextPosition at, List<LodeNode> maps)
	{
		Dictionary<string, int> places = new(StringComparer.Ordinal);
		List<KeyValuePair<string, LodeNode>> entries = [];
		foreach (LodeNode node in maps)
		{
			foreach (KeyValuePair<string, LodeNode> entry in ((LodeMap)node).Entries)
			{
				if (places.TryGetValue(entry.Key, out int place))
				{
					entries[place] = entry;
				}
				else
				{
					Count(scope, 1, at);
					places.Add(entry.Key, entries.Count);
					entries.Add(entry);
				}
			}
		}

		return new LodeMap(entries);
	}

	private LodeList Split(Scope scope, TextPosition at, string text, string separator)
	{
		// The search can compare the whole separator at every place, so it is charged as that before it is done.
		long blocks = (Encoding.UTF8.GetByteCount(text) + 63L) / 64;
		ChargeSteps(scope, blocks * ((Encoding.UTF8.GetByteCount(separator) + 63L) / 64));
		int parts = text.AsSpan().Count(separator) + 1;
		Count(scope, parts, at);
		List<LodeNode> items = new(parts);
		foreach (string part in text.Split(separator, StringSplitOptions.None))
		{
			items.Add(Create(scope, at, part));
		}

		return new LodeList(items);
	}

	// The simple case mappings, which map one scalar value to one.
	private static string ChangeCase(string text, bool upper)
	{
		StringBuilder changed = new(text.Length);
		Span<char> units = stackalloc char[2];
		foreach (Rune rune in text.EnumerateRunes())
		{
			Rune mapped = upper ? Rune.ToUpperInvariant(rune) : Rune.ToLowerInvariant(rune);
			changed.Append(units[..mapped.EncodeToUtf16(units)]);
		}

		return changed.ToString();
	}

	// Checks the size of a string before it is joined, and counts its bytes.
	private LodeString Join(Scope scope, TextPosition at, string[] parts, string separator)
	{
		long bytes = 0;
		foreach (string part in parts)
		{
			bytes += Encoding.UTF8.GetByteCount(part);
		}

		bytes += parts.Length > 1 ? (long)Encoding.UTF8.GetByteCount(separator) * (parts.Length - 1) : 0;
		Bytes(scope, at, bytes);
		return new LodeString(string.Join(separator, parts));
	}

	private LodeString Create(Scope scope, TextPosition at, string text)
	{
		Bytes(scope, at, Encoding.UTF8.GetByteCount(text));
		return new LodeString(text);
	}

	private void Bytes(Scope scope, TextPosition at, long bytes)
	{
		if (bytes > Limits.MaxStringBytes)
		{
			throw Error(scope, DiagnosticCodes.GBLD0013, at, Text(Limits.MaxStringBytes));
		}

		if (!_budget.TryCountComputedBytes(bytes))
		{
			throw Error(scope, DiagnosticCodes.GBLD0021, at, Text(Limits.MaxComputedBytes));
		}
	}

	// The text that interpolation gives a value; null for a value that has none.
	internal static string? TextOf(LodeNode value)
		=> value switch
		{
			LodeString text => text.Value,
			LodeBoolean boolean => boolean.Value ? "true" : "false",
			LodeInteger integer => integer.Value.ToString(CultureInfo.InvariantCulture),
			LodeNumber number => number.Text,
			LodeTimestamp timestamp => CanonicalText.Timestamp(timestamp.Value),
			LodeDate date => date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
			LodeTime time => time.Value.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
			LodeDuration duration => CanonicalText.Duration(duration.Value.Ticks),
			LodeUuid uuid => uuid.Value.ToString("D"),
			LodeIpAddress address => CanonicalText.Address(address.Value),
			LodeUri uri => uri.Text,
			_ => null,
		};
}
