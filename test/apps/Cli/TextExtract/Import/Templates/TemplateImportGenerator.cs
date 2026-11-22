// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Generates legacy templates from the grammar of section 3.1 of docs/dev/textextract/converter-spec.md with a seeded, deterministic generator: the same seed gives the same
/// template on every run and every machine. A generated template uses only constructs that the importer converts and the engine
/// accepts, so conversion must succeed.
/// </summary>
internal static class TemplateImportGenerator
{
	/// <summary>Generates the legacy template of a seed.</summary>
	/// <param name="seed">The seed.</param>
	/// <returns>The template and its expectations.</returns>
	internal static GeneratedLegacyTemplate Generate(int seed)
	{
		Random64 random = new(seed);
		List<string> lines = [];
		List<string> comments = [];
		List<ExpectedField> fields = [];

		AddComments(random, lines, comments, random.Next(3));

		string[] names = ValueNames();
		Shuffle(random, names);
		int valueCount = 1 + random.Next(8);
		for (int index = 0; index < valueCount; index++)
		{
			lines.Add(ValueLine(random, names[index], fields));
			if (random.Next(4) == 0)
			{
				AddComments(random, lines, comments, 1);
			}

			if (random.Next(8) == 0)
			{
				lines.Add(BlankLine(random));
			}
		}

		AddBlankLines(random, lines, random.Next(3));
		AddComments(random, lines, comments, random.Next(2));
		if (random.Next(3) == 0)
		{
			AddBlankLines(random, lines, 1);
		}

		string[] otherStates = OtherStates();
		Shuffle(random, otherStates);
		int ordinaryCount = random.Next(4);
		List<string> ordinary = ["Start"];
		for (int index = 0; index < ordinaryCount; index++)
		{
			ordinary.Add(otherStates[index]);
		}

		List<string> blocks = [.. ordinary.Skip(1)];
		bool hasEnd = random.Next(3) == 0;
		bool hasEof = random.Next(3) == 0;
		if (hasEnd)
		{
			blocks.Insert(random.Next(blocks.Count + 1), "End");
		}

		if (hasEof)
		{
			blocks.Insert(random.Next(blocks.Count + 1), "EOF");
		}

		blocks.Insert(0, "Start");
		List<string> targets = [.. ordinary, "End", "EOF"];
		int ruleCount = 0;
		for (int index = 0; index < blocks.Count; index++)
		{
			if (index > 0)
			{
				AddBlankLines(random, lines, 1 + random.Next(2));
				if (random.Next(3) == 0)
				{
					AddComments(random, lines, comments, 1);
					AddBlankLines(random, lines, 1);
				}
			}

			string block = blocks[index];
			lines.Add(block + (random.Next(5) == 0 ? Blanks(random) : string.Empty));
			if (block is "End" or "EOF")
			{
				if (random.Next(4) == 0)
				{
					AddComments(random, lines, comments, 1);
				}

				continue;
			}

			int rules = random.Next(7);
			for (int rule = 0; rule < rules; rule++)
			{
				if (random.Next(6) == 0)
				{
					AddComments(random, lines, comments, 1);
				}

				lines.Add(RuleLine(random, fields, targets));
				ruleCount++;
			}
		}

		if (random.Next(3) == 0)
		{
			AddBlankLines(random, lines, 1 + random.Next(2));
		}

		string legacy = string.Join('\n', lines) + "\n";
		int endCount = hasEnd ? 1 : 0;
		return new GeneratedLegacyTemplate(legacy, fields, ordinary, hasEof, ruleCount, comments, lines.Count, endCount);
	}

	private static string[] ValueNames()
	{
		return ["HOST", "IP", "Name", "MAC", "Vlan", "STATUS", "Port_1", "_tag", "X9", "Descr", "Iface", "Mtu"];
	}

	private static string[] OtherStates()
	{
		return ["S1", "Done", "80211n", "Idle_2", "Collect", "Wait"];
	}

	private static string[] OptionLists()
	{
		return
		[
			string.Empty,
			string.Empty,
			string.Empty,
			"Filldown",
			"Required",
			"List",
			"Key",
			"Fillup",
			"Filldown,Required",
			"Required,Filldown",
			"Required,List",
			"List,Required",
			"Filldown,List",
			"List,Filldown",
			"Key,Required",
			"Required,Key",
			"Key,Filldown",
			"Filldown,Key",
			"Key,Required,Filldown",
			"Required,Filldown,List",
			"List,Required,Filldown",
		];
	}

	private static (string Source, string Expected)[] Bodies()
	{
		return
		[
			(@"\S+", @"\S+"),
			(@"\d+", @"\d+"),
			(@"[^\s]+", @"[^\s]+"),
			("up|down", "up|down"),
			(@"\d+\.\d+\.\d+\.\d+", @"\d+\.\d+\.\d+\.\d+"),
			("[0-9a-f]{2}(:[0-9a-f]{2}){5}", "[0-9a-f]{2}(:[0-9a-f]{2}){5}"),
			(".+?", ".+?"),
			(@"\w+(?:-\w+)*", @"\w+(?:-\w+)*"),
			(@"\S+ \S+", @"\S+ \S+"),
			(@"[A-Za-z]+\d*", @"[A-Za-z]+\d*"),
			(@"\d{1,3}", @"\d{1,3}"),
			(@"\d{,3}", @"\d{0,3}"),
			(@"(a|b)\d", @"(a|b)\d"),
			("[A-Z][a-z]*", "[A-Z][a-z]*"),
		];
	}

	private static string[] PatternPieces()
	{
		return
		[
			"abc",
			@"\s+",
			@"\S+",
			@"\d+",
			"[A-Z]",
			"(?:x|y)",
			" ",
			".*",
			@"\.",
			".*?",
			@"\b",
			@"\s*",
			"a{2}",
			"[a-z]{,3}",
			@"(?=\s)",
			"up->mcast",
			"x",
			"-",
			"#",
		];
	}

	private static string[] BareWords()
	{
		return ["oops", "Bad", "x1"];
	}

	private static string ValueLine(Random64 random, string name, List<ExpectedField> fields)
	{
		string[] optionLists = OptionLists();
		string options = optionLists[random.Next(optionLists.Length)];
		(string Source, string Expected)[] bodies = Bodies();
		(string Source, string Expected) body = bodies[random.Next(bodies.Length)];
		string[] words = options.Length == 0 ? [] : options.Split(',');
		fields.Add(new ExpectedField(
			name,
			body.Expected,
			words.Contains("Filldown"),
			words.Contains("Fillup"),
			words.Contains("List"),
			words.Contains("Required"),
			words.Contains("Key")));

		string separator = Separator(random);
		string line = "Value" + separator + (options.Length == 0 ? string.Empty : options + Separator(random)) + name + Separator(random) + "(" + body.Source + ")";
		return random.Next(4) == 0 ? line + Blanks(random) : line;
	}

	private static string RuleLine(Random64 random, List<ExpectedField> fields, List<string> targets)
	{
		string[] pieces = PatternPieces();
		List<string> available = [.. fields.Select(static field => field.Name)];
		StringBuilder pattern = new("^");
		int count = 1 + random.Next(5);
		for (int index = 0; index < count; index++)
		{
			if (available.Count > 0 && random.Next(2) == 0)
			{
				int pick = random.Next(available.Count);
				pattern.Append("${").Append(available[pick]).Append('}');
				available.RemoveAt(pick);
				int quantifier = random.Next(6);
				if (quantifier == 0)
				{
					pattern.Append('?');
				}
				else if (quantifier == 1)
				{
					pattern.Append('*');
				}
			}
			else
			{
				pattern.Append(pieces[random.Next(pieces.Length)]);
			}
		}

		if (random.Next(5) == 0)
		{
			pattern.Append("$$");
		}

		string[] indents = ["  ", " ", "\t", " \t", "    "];
		string indent = indents[random.Next(indents.Length)];
		string action = ActionText(random, targets);
		if (action.Length == 0)
		{
			return indent + pattern + (random.Next(4) == 0 ? Blanks(random) : string.Empty) + (random.Next(8) == 0 ? " ->" : string.Empty);
		}

		string[] arrows = [" -> ", "\t-> ", " ->  ", " ->\t"];
		return indent + pattern + arrows[random.Next(arrows.Length)] + action + (random.Next(5) == 0 ? Blanks(random) : string.Empty);
	}

	private static string ActionText(Random64 random, List<string> targets)
	{
		string[] records = ["Record", "NoRecord", "Clear", "Clearall"];
		string[] lineOps = ["Next", "Continue"];
		switch (random.Next(9))
		{
			case 0:
			case 1:
				return string.Empty;
			case 2:
				return lineOps[random.Next(2)];
			case 3:
				return records[random.Next(records.Length)];
			case 4:
				return lineOps[random.Next(2)] + "." + records[random.Next(records.Length)];
			case 5:
				return targets[random.Next(targets.Count)];
			case 6:
				return (random.Next(2) == 0 ? "Next " : string.Empty) + targets[random.Next(targets.Count)];
			case 7:
				return (random.Next(2) == 0 ? "Next." : string.Empty) + records[random.Next(records.Length)] + " " + targets[random.Next(targets.Count)];
			default:
				string[] words = BareWords();
				return random.Next(4) switch
				{
					0 => "Error",
					1 => "Error \"\"",
					2 => "Error \"message " + words[random.Next(words.Length)] + " \\ # {{x}}\"",
					_ => "Error " + words[random.Next(words.Length)],
				};
		}
	}

	private static void AddComments(Random64 random, List<string> lines, List<string> expected, int count)
	{
		string[] texts = ["# note", "#x", "##", "# rule: ^foo ${A} -> Record", "# trailing   ", "# tab\tinside", "# Value DISABLED (\\S+)", "#", "# a `b` {{c}}"];
		string[] indents = [string.Empty, string.Empty, " ", "  ", "    ", "\t"];
		for (int index = 0; index < count; index++)
		{
			string indent = indents[random.Next(indents.Length)];
			string text = texts[random.Next(texts.Length)];
			string trailing = random.Next(3) == 0 ? Blanks(random) : string.Empty;
			lines.Add(indent + text + trailing);
			expected.Add((indent.Length == 0 ? string.Empty : "  ") + text.TrimEnd(' ', '\t'));
		}
	}

	private static void AddBlankLines(Random64 random, List<string> lines, int count)
	{
		for (int index = 0; index < count; index++)
		{
			lines.Add(BlankLine(random));
		}
	}

	private static string BlankLine(Random64 random)
	{
		string[] blanks = [string.Empty, string.Empty, string.Empty, "  ", "\t", " \t "];
		return blanks[random.Next(blanks.Length)];
	}

	private static string Blanks(Random64 random)
	{
		string[] blanks = [" ", "  ", "\t", " \t"];
		return blanks[random.Next(blanks.Length)];
	}

	private static string Separator(Random64 random)
	{
		string[] separators = [" ", " ", " ", "  ", "\t"];
		return separators[random.Next(separators.Length)];
	}

	private static void Shuffle(Random64 random, string[] items)
	{
		for (int index = items.Length - 1; index > 0; index--)
		{
			int other = random.Next(index + 1);
			(items[index], items[other]) = (items[other], items[index]);
		}
	}

	/// <summary>A small deterministic generator (SplitMix64) so that the same seed gives the same sequence on every platform.</summary>
	private sealed class Random64
	{
		private ulong _state;

		internal Random64(int seed)
		{
			_state = unchecked((ulong)seed * 0x9E3779B97F4A7C15UL) + 0x1234567UL;
		}

		/// <summary>Returns the next number in <c>[0, maxExclusive)</c>.</summary>
		/// <param name="maxExclusive">The exclusive upper bound, greater than zero.</param>
		/// <returns>The number.</returns>
		internal int Next(int maxExclusive)
		{
			unchecked
			{
				_state += 0x9E3779B97F4A7C15UL;
				ulong z = _state;
				z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
				z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
				z ^= z >> 31;
				return (int)(z % (ulong)maxExclusive);
			}
		}
	}
}
