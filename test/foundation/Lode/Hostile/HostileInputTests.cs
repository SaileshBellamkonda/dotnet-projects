// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.Lode.Serialization;
using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Hostile;

/// <summary>
/// Reads input that is built to exhaust the reader or to make it do what it must not.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seed makes the mutations the same in every run.")]
public sealed class HostileInputTests
{
	private const int HUGE = 15 * 1024 * 1024;
	private const int SMALL_STACK = 256 * 1024;

	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(5);

	private const string EVERY_CONSTRUCT = "%lode 1.0\n%profile data\n// line\n/* block /* nested */ */\n"
		+ "a: 1; b: -2.5e3\n/- c: [1, 2]\nd: true; e: false\nf: null\n"
		+ "g: \"text\\n\\u0041\"\nh: r#\"raw \" quote\"#\ni: \"\"\"\n  many\n  lines\n  \"\"\"\n"
		+ "j: b\"AQID\"\nk: 2026-12-12T09:30:00+02:00\nl: 2026-12-12\nm: 09:30:00\nn: 1h30min\n"
		+ "o: @uuid(\"3f2b8c1e-4d5a-4c7e-9a10-2b6f0d8e7a11\")\np: @Tag({ x: [ 1\n 2 ] })\nq.r.s: 1\n"
		+ "server \"eu\" \"one\" { port: 8080 }\n\"quoted key\": {}\nt: []\n";

	/// <summary>Deep nesting of every kind stops at the depth limit and never exhausts a small stack.</summary>
	/// <param name="opening">What opens one level.</param>
	/// <param name="ending">What follows all the levels.</param>
	/// <param name="column">The column of the level beyond the limit.</param>
	[Theory]
	[Trait("Case", "TC-HOSTILE-001")]
	[InlineData("[", "", 65)]
	[InlineData("{a:", "", 193)]
	[InlineData("@a(", "", 192)]
	[InlineData("a.", "a: 1", 127)]
	public void ReadDocument_ShouldStopDeepNestingOnASmallStack(string opening, string ending, int column)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(opening);
		byte[] utf8 = Encoding.UTF8.GetBytes(Repeat(opening, 1_000_000) + ending);
		LodeReadOutcome? outcome = null;
		Thread thread = new(() => outcome = LodeInput.Read(utf8), SMALL_STACK);

		// Act
		thread.Start();
		thread.Join();

		// Assert
		LodeDiagnostic diagnostic = Assert.Single(Assert.IsType<LodeReadOutcome>(outcome).Diagnostics);
		Assert.Equal(("GBLD0011", 1, column), (diagnostic.Code, diagnostic.Line, diagnostic.Column));
	}

	/// <summary>A duplicate among very many keys is found quickly.</summary>
	[Fact]
	[Trait("Case", "TC-HOSTILE-002")]
	public void ReadDocument_ShouldFindADuplicateAmongManyKeys()
	{
		// Arrange
		string document = string.Concat(Enumerable.Range(0, 200000).Select(i => FormattableString.Invariant($"k{i}: 1\n"))) + "k0: 2";

		// Act
		(LodeReadOutcome outcome, TimeSpan taken) = Timed(Encoding.UTF8.GetBytes(document));

		// Assert
		Assert.Equal("GBLD0302", Assert.Single(outcome.Diagnostics).Code);
		Assert.InRange(taken, TimeSpan.Zero, _patience);
	}

	/// <summary>Keys that look alike do not make reading slow.</summary>
	/// <param name="prefix">What every key starts with.</param>
	/// <param name="suffix">What every key ends with.</param>
	/// <param name="nested">Whether the keys are read into a map under the first one.</param>
	[Theory]
	[Trait("Case", "TC-HOSTILE-003")]
	[InlineData("aaaaaaaaaaaaaaaa", "zzzzzzzzzzzzzzzz", false)]
	[InlineData("p.k", "", true)]
	public void ReadDocument_ShouldReadManyKeysThatLookAlike(string prefix, string suffix, bool nested)
	{
		// Arrange
		string document = string.Concat(Enumerable.Range(0, 50000).Select(i => FormattableString.Invariant($"{prefix}{i:D6}{suffix}: 1\n")));

		// Act
		(LodeReadOutcome outcome, TimeSpan taken) = Timed(Encoding.UTF8.GetBytes(document));

		// Assert
		LodeMap root = Assert.IsType<LodeMap>(outcome.AssertRead());
		LodeMap map = nested ? Assert.IsType<LodeMap>(Assert.Single(root.Entries).Value) : root;
		Assert.Equal(50000, map.Entries.Count);
		Assert.InRange(taken, TimeSpan.Zero, _patience);
	}

	/// <summary>One huge token is refused without a copy of it.</summary>
	/// <param name="start">What stands before the token.</param>
	/// <param name="filler">The character that the token is made of.</param>
	/// <param name="ending">What follows the token.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-HOSTILE-004")]
	[InlineData("a: \"", 'x', "", "GBLD0013", 4)]
	[InlineData("a: r#\"", 'x', "", "GBLD0013", 4)]
	[InlineData("/*", 'x', "", "GBLD0107", 1)]
	[InlineData("", 'k', ": 1", "GBLD0014", 1)]
	[InlineData("a: @", 'T', "", "GBLD0014", 4)]
	[InlineData("a: ", '1', "", "GBLD0015", 4)]
	public void ReadDocument_ShouldRefuseAHugeTokenInBoundedWork(string start, char filler, string ending, string code, int column)
	{
		// Arrange
		byte[] utf8 = Encoding.UTF8.GetBytes(start + new string(filler, HUGE) + ending);
		Stopwatch watch = Stopwatch.StartNew();

		// Act
		(LodeReadOutcome outcome, long allocated) = LodeInput.ReadMeasured(utf8);

		// Assert
		LodeDiagnostic diagnostic = Assert.Single(outcome.Diagnostics);
		Assert.Equal(code, diagnostic.Code);
		Assert.Equal(column, diagnostic.Column);
		// A string is kept in two bytes a character up to its limit; a copy of the whole token would take twice the input.
		Assert.InRange(allocated, 0, (2L * new LodeLimits().MaxStringBytes) + (1024 * 1024));
		Assert.InRange(watch.Elapsed, TimeSpan.Zero, _patience);
	}

	/// <summary>Bytes that are no UTF-8 are refused wherever they stand.</summary>
	/// <param name="bad">The bytes, in hexadecimal.</param>
	/// <param name="before">The text before them.</param>
	/// <param name="after">The text after them.</param>
	[Theory]
	[Trait("Case", "TC-HOSTILE-005")]
	[MemberData(nameof(InvalidUtf8))]
	public void ReadDocument_ShouldRefuseInvalidUtf8Anywhere(string bad, string before, string after)
	{
		// Arrange
		byte[] utf8 = [.. Encoding.UTF8.GetBytes(before), .. LodeInput.Bytes(bad), .. Encoding.UTF8.GetBytes(after)];

		// Act
		LodeReadOutcome outcome = LodeInput.Read(utf8);

		// Assert
		Assert.Equal("GBLD0001", Assert.Single(outcome.Diagnostics).Code);
		Assert.Null(outcome.Result.Document);
	}

	/// <summary>Gets an overlong form, a cut sequence and a lone continuation byte, each in every place.</summary>
	/// <value>The bytes and the text around them.</value>
	public static TheoryData<string, string, string> InvalidUtf8
	{
		get
		{
			TheoryData<string, string, string> rows = [];
			foreach (string bad in (string[])["C0AF", "E282", "80"])
			{
				rows.Add(bad, "k", ": 1");
				rows.Add(bad, "a: \"x", "\"");
				rows.Add(bad, "// ", "\na: 1");
				rows.Add(bad, "a: ", " 1");
				rows.Add(bad, "a: 1 ", string.Empty);
			}

			return rows;
		}
	}

	/// <summary>Every cut of a document that uses every construct gives data or diagnostics.</summary>
	[Fact]
	[Trait("Case", "TC-HOSTILE-006")]
	public void ReadDocument_ShouldAnswerEveryPrefix()
	{
		// Arrange
		byte[] document = Encoding.UTF8.GetBytes(EVERY_CONSTRUCT);
		LodeInput.Read(document).AssertRead();

		// Act
		string[] wrong = [.. Enumerable.Range(0, document.Length).Select(length => Fault(document[..length])).OfType<string>()];

		// Assert
		Assert.Empty(wrong);
	}

	/// <summary>Random changes of such a document give data or diagnostics.</summary>
	[Fact]
	[Trait("Case", "TC-HOSTILE-006")]
	public void ReadDocument_ShouldAnswerRandomMutations()
	{
		// Arrange
		byte[] document = Encoding.UTF8.GetBytes(EVERY_CONSTRUCT);
		Random random = new(20261231);
		byte[][] mutations = [.. Enumerable.Range(0, 10000).Select(_ => Mutate(document, random))];

		// Act
		string[] wrong = [.. mutations.Select(Fault).OfType<string>()];

		// Assert
		Assert.Empty(wrong);
	}

	/// <summary>A tag cannot choose a type that the program did not register.</summary>
	/// <param name="document">The document.</param>
	/// <param name="code">The expected code.</param>
	[Theory]
	[Trait("Case", "TC-HOSTILE-007")]
	[InlineData("@System.IO.FileInfo(\"x\")", "GBLD0306")]
	[InlineData("@Only({ x: 1 })", "GBLD0306")]
	[InlineData("@uri([\"x\"])", "GBLD0303")]
	public void Deserialize_ShouldConstructNothingFromAForeignTag(string document, string code)
	{
		// Act
		LodeDeserializeResult<Shape> result = LodeSerializer.Deserialize<Shape>(Encoding.UTF8.GetBytes(document), new CorpusRegistry());

		// Assert
		Assert.Equal(code, Assert.Single(result.Diagnostics).Code);
		Assert.Null(result.Value);
	}

	private static string Repeat(string text, int count)
		=> new StringBuilder(text.Length * count).Insert(0, text, count).ToString();

	private static (LodeReadOutcome Outcome, TimeSpan Taken) Timed(byte[] utf8)
	{
		Stopwatch watch = Stopwatch.StartNew();
		LodeReadOutcome outcome = LodeInput.Read(utf8);
		return (outcome, watch.Elapsed);
	}

	// One to four bytes are replaced, removed or inserted.
	private static byte[] Mutate(byte[] document, Random random)
	{
		List<byte> bytes = [.. document];
		for (int change = random.Next(1, 5); change > 0; change--)
		{
			int place = random.Next(bytes.Count);
			switch (random.Next(3))
			{
				case 0:
					bytes[place] = (byte)random.Next(256);
					break;
				case 1:
					bytes.RemoveAt(place);
					break;
				default:
					bytes.Insert(place, document[random.Next(document.Length)]);
					break;
			}
		}

		return [.. bytes];
	}

	// What is wrong with the answer to an input, or null.
	private static string? Fault(byte[] utf8)
	{
		LodeReadOutcome outcome = LodeInput.Read(utf8);
		bool failed = outcome.Diagnostics.Any(d => d.Severity == LodeDiagnosticSeverity.Error);
		int lines = utf8.Count(b => b == (byte)'\n') + 1;
		bool outside = outcome.Diagnostics.Any(d => d.ByteOffset > utf8.Length || d.Line > lines);
		return failed == (outcome.Result.Document is null) && !outside ? null : Convert.ToHexString(utf8);
	}
}
