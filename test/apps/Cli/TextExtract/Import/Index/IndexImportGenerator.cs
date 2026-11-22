// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Builds legacy indexes from the grammar of section 3.5 of docs/dev/textextract/converter-spec.md, together with the catalog each must become. The legacy text and the
/// expected patterns are both written from one abstract description (words, completion groups, regular expression pieces), so
/// the expected text does not come from reading the legacy text back.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator makes the generated texts reproducible; nothing here is security relevant.")]
internal static class IndexImportGenerator
{
	private static readonly string[] NAME_SEGMENTS = ["cisco", "ios", "show", "version", "arp", "hp", "procurve", "x1", "b2", "7z", "fab-ric", "a.b", "_u"];

	private static readonly string[] WORDS = ["show", "ip", "route", "interface", "brief", "vrf", "bgp", "summary", "neighbors", "inventory"];

	private static readonly string[] REGEX_PIECES = ["\\S+", "\\d+", "(vrf|all)", "\\d{1,3}", "[a-z]+", "(?:ip|ipv6)"];

	private static readonly string[] REGEX_SAMPLES = ["x1", "42", "vrf", "12", "abc", "ipv6"];

	private static readonly (string Pattern, string Sample)[] PLATFORMS =
	[
		("cisco_ios", "cisco_ios"),
		("hp_procurve", "hp_procurve"),
		("(hp|aruba)_procurve", "aruba_procurve"),
		(".*vyos.*", "xvyosy"),
		("cisco_(asa|ftd)", "cisco_ftd"),
		("linux", "linux"),
		("a10", "a10"),
	];

	private static readonly string[] PADDINGS = ["", "", " ", "  ", "\t", " \t"];

	private static readonly string[] COMMENT_TEXTS = ["", " note", "  two  spaces  ", " tab\tinside", " x, y, z", "no space", " caf\u00E9"];

	private static readonly string[] HEADERS =
	[
		"Template, Hostname, Platform, Command",
		"template, hostname, platform, command",
		"TEMPLATE,HOSTNAME,PLATFORM,COMMAND",
		"  Template ,Hostname, Platform ,  Command  ",
	];

	/// <summary>Generates the legacy index of a seed.</summary>
	/// <param name="seed">The seed of the generator.</param>
	/// <returns>The index and its expected conversion.</returns>
	internal static GeneratedLegacyIndex Generate(int seed)
	{
		Random random = new(seed);
		List<string> legacy = [];
		List<string> body = [];
		List<GeneratedIndexEntry> entries = [];

		int prefix = random.Next(0, 4);
		for (int i = 0; i < prefix; i++)
		{
			AddFiller(random, legacy, body);
		}

		legacy.Add(Pick(random, HEADERS));

		int items = random.Next(1, 11);
		for (int i = 0; i < items; i++)
		{
			int kind = random.Next(0, 100);
			if (kind < 75 || i == 0)
			{
				AddEntry(random, legacy, body, entries);
			}
			else
			{
				AddFiller(random, legacy, body);
			}
		}

		if (legacy[^1].Length == 0)
		{
			legacy[^1] = " ";
		}

		return new GeneratedLegacyIndex(legacy, random.Next(0, 5) == 0, body, entries);
	}

	private static string Pick(Random random, string[] values)
	{
		return values[random.Next(values.Length)];
	}

	private static void AddFiller(Random random, List<string> legacy, List<string> body)
	{
		if (random.Next(0, 2) == 0)
		{
			legacy.Add(Pick(random, ["", " ", "\t ", "  "]));
			body.Add(string.Empty);
			return;
		}

		string text = Pick(random, COMMENT_TEXTS);
		legacy.Add(Pick(random, PADDINGS) + "#" + text + Pick(random, PADDINGS));
		body.Add(("#" + text).TrimEnd(' ', '\t'));
	}

	private static void AddEntry(Random random, List<string> legacy, List<string> body, List<GeneratedIndexEntry> entries)
	{
		int count = random.Next(1, 5);
		List<string> names = [];
		List<string> written = [];
		for (int i = 0; i < count; i++)
		{
			string name = string.Join('_', Enumerable.Range(0, random.Next(1, 4)).Select(_ => Pick(random, NAME_SEGMENTS)));
			names.Add(name);
			written.Add(random.Next(0, 2) == 0 ? name + ".textfsm" : name);
		}

		(string platform, string platformSample) = PLATFORMS[random.Next(PLATFORMS.Length)];
		(CommandText command, string full, string minimal) = BuildCommand(random);
		string hostname = random.Next(0, 2) == 0 ? ".*" : ".*^";

		string line = Pick(random, PADDINGS) + string.Join(':', written) + Pick(random, PADDINGS)
			+ "," + Pick(random, PADDINGS) + hostname + Pick(random, PADDINGS)
			+ "," + Pick(random, PADDINGS) + platform + Pick(random, PADDINGS)
			+ "," + Pick(random, PADDINGS) + command.Legacy + Pick(random, PADDINGS);
		legacy.Add(line);

		entries.Add(new GeneratedIndexEntry(names, platform, platformSample, command.Pattern, full, minimal, body.Count));
		body.Add("entry `" + platform + "` `" + command.Pattern + "` uses " + string.Join(", ", names));
	}

	private static (CommandText Command, string Full, string Minimal) BuildCommand(Random random)
	{
		int tokens = random.Next(1, 5);
		List<string> legacy = [];
		List<string> pattern = [];
		List<string> full = [];
		List<string> minimal = [];

		for (int i = 0; i < tokens; i++)
		{
			int kind = random.Next(0, 10);
			string word = Pick(random, WORDS);
			if (kind < 3)
			{
				legacy.Add(word);
				pattern.Add(word);
				full.Add(word);
				minimal.Add(word);
			}
			else if (kind < 6)
			{
				int cut = random.Next(1, word.Length);
				legacy.Add(word[..cut] + "[[" + word[cut..] + "]]");
				pattern.Add(word[..cut] + Nest(word[cut..]));
				full.Add(word);
				minimal.Add(word[..cut]);
			}
			else if (kind < 7)
			{
				string other = Pick(random, WORDS);
				int first = random.Next(1, word.Length);
				int second = random.Next(1, other.Length);
				legacy.Add(word[..first] + "[[" + word[first..] + "]]" + other[..second] + "[[" + other[second..] + "]]");
				pattern.Add(word[..first] + Nest(word[first..]) + other[..second] + Nest(other[second..]));
				full.Add(word + other);
				minimal.Add(word[..first] + other[..second]);
			}
			else if (kind < 8)
			{
				legacy.Add("(vr[[f]]|all)");
				pattern.Add("(vr" + Nest("f") + "|all)");
				full.Add("vrf");
				minimal.Add("vr");
			}
			else
			{
				int piece = random.Next(REGEX_PIECES.Length);
				legacy.Add(REGEX_PIECES[piece]);
				pattern.Add(REGEX_PIECES[piece]);
				full.Add(REGEX_SAMPLES[piece]);
				minimal.Add(REGEX_SAMPLES[piece]);
			}
		}

		string anchor = random.Next(0, 4) == 0 ? "$" : string.Empty;
		return (new CommandText(string.Join(' ', legacy) + anchor, string.Join(' ', pattern) + anchor), string.Join(' ', full), string.Join(' ', minimal));
	}

	private static string Nest(string letters)
	{
		StringBuilder builder = new();
		foreach (char letter in letters)
		{
			builder.Append('(').Append(letter);
		}

		for (int i = 0; i < letters.Length; i++)
		{
			builder.Append(")?");
		}

		return builder.ToString();
	}

	private readonly record struct CommandText(string Legacy, string Pattern);
}
