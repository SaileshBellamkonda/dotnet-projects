// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// A property test of <see cref="TerminalText.RemoveEscapeSequences"/> over seeded pseudo-random input: printable text with well-formed control sequences (an escape character, a left bracket, parameter characters,
/// intermediate characters and one final character other than the insert-line letter) between and around the pieces. Whatever the sequences are, the result is the text with the sequences cut out: no
/// text character is lost, none is added and none changes its place.
/// </summary>
/// <remarks>
/// Every seed gives the same input on every run.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the property test reproducible; nothing here is security related.")]
public sealed class TerminalTextGrammarPropertyTests
{
	private const char ESC_CHAR = '\u001b';

	private const char INSERT_LINE = 'L';

	private const string NUMERIC_PARAMETER_BYTES = "0123456789;";

	private const int SEED_COUNT = 200;

	// Printable ASCII, a tab, and a few characters beyond ASCII. The text never holds the escape character.
	private static readonly string _textAlphabet = string.Concat(Enumerable.Range(0x20, 0x5f).Select(static code => (char)code)) + "\téü中→";

	// Every final character of the grammar except the insert-line letter, which has its own rules.
	private static readonly string _finalBytes = string.Concat(Enumerable.Range(0x40, 0x3f).Select(static code => (char)code)).Replace(INSERT_LINE.ToString(), string.Empty, StringComparison.Ordinal);

	/// <summary>Gets the seeds of the property test.</summary>
	public static TheoryData<int> Seeds => [.. Enumerable.Range(1, SEED_COUNT)];

	private static string NextText(Random random)
	{
		int length = random.Next(0, 16);
		StringBuilder text = new(length);
		for (int i = 0; i < length; i++)
		{
			text.Append(_textAlphabet[random.Next(_textAlphabet.Length)]);
		}

		return text.ToString();
	}

	// The sequence without its escape character. Half of them have digits and semicolons only, the usual shape; the others take any parameter character.
	private static string NextSequence(Random random)
	{
		StringBuilder sequence = new("[");
		bool numeric = random.Next(2) == 0;
		int parameterLength = random.Next(0, 9);
		for (int i = 0; i < parameterLength; i++)
		{
			sequence.Append(numeric ? NUMERIC_PARAMETER_BYTES[random.Next(NUMERIC_PARAMETER_BYTES.Length)] : (char)random.Next(0x30, 0x40));
		}

		int intermediateLength = random.Next(4) == 0 ? random.Next(1, 3) : 0;
		for (int i = 0; i < intermediateLength; i++)
		{
			sequence.Append((char)random.Next(0x20, 0x30));
		}

		sequence.Append(_finalBytes[random.Next(_finalBytes.Length)]);
		return sequence.ToString();
	}

	private static bool IsWellFormed(string sequence)
	{
		if (sequence.Length < 2 || sequence[0] != '[')
		{
			return false;
		}

		int index = 1;
		while (index < sequence.Length && sequence[index] is >= '0' and <= '?')
		{
			index++;
		}

		while (index < sequence.Length && sequence[index] is >= ' ' and <= '/')
		{
			index++;
		}

		return index == sequence.Length - 1 && sequence[index] is >= '@' and <= '~';
	}

	/// <summary>
	/// Verifies that for random printable text with random well-formed sequences between and around the pieces, removal leaves exactly the text, in its order.
	/// </summary>
	/// <param name="seed">The seed of the pseudo-random input.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void RemoveEscapeSequences_WithRandomWellFormedSequencesAmongRandomText_LeavesOnlyTheTextInItsOrder(int seed)
	{
		// Arrange
		Random random = new(seed);
		StringBuilder input = new();
		StringBuilder expected = new();
		int pieces = random.Next(1, 12);
		for (int piece = 0; piece < pieces; piece++)
		{
			string text = NextText(random);
			input.Append(text);
			expected.Append(text);
			// The first piece always has a sequence after it, so no input is free of them.
			int sequences = random.Next(piece == 0 ? 1 : 0, 4);
			for (int i = 0; i < sequences; i++)
			{
				input.Append(ESC_CHAR).Append(NextSequence(random));
			}
		}

		// Act
		string result = TerminalText.RemoveEscapeSequences(input.ToString(), "\n");

		// Assert
		Assert.Equal(expected.ToString(), result);
	}

	/// <summary>
	/// Verifies the generator of this class: every sequence it produces is well formed and none ends in the insert-line letter.
	/// </summary>
	[Fact]
	public void NextSequence_WhenGenerated_IsWellFormedAndNeverEndsInTheInsertLineLetter()
	{
		// Arrange
		Random random = new(7);

		// Act
		string[] sequences = [.. Enumerable.Range(0, 5000).Select(_ => NextSequence(random))];

		// Assert
		Assert.All(sequences, static sequence => Assert.True(IsWellFormed(sequence)));
		Assert.DoesNotContain(sequences, static sequence => sequence[^1] == INSERT_LINE);
		Assert.True(sequences.Distinct(StringComparer.Ordinal).Count() > 100);
	}
}
