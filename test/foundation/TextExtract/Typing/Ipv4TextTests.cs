// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the dotted-quad reader and writer of the <c>ipv4</c> type (section 5.1 of the TextExtract specification): the shape is checked here, so the shorthand
/// forms that a general address parser accepts are refused.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The texts are generated from a fixed seed so that a failure reproduces; nothing here is security related.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Ipv4TextTests
{
	/// <summary>Texts that <see cref="System.Net.IPAddress.TryParse(string, out System.Net.IPAddress)"/> accepts or may accept and that the type must refuse.</summary>
	public static TheoryData<string> Shorthands => new()
	{
		"1",
		"127.1",
		"1.2.3",
		"1.2.3.4.",
		".1.2.3.4",
		"0x7f.0.0.1",
		"0177.0.0.1",
		"4294967295",
		"3232235777",
		"1.2.3.4\0",
		"1.2.3.\u0664",
		"1.2.3.4%1",
		"1.2.3.4:80",
		"1.2.3.4 ",
		"\t1.2.3.4",
		"1.2. 3.4",
		"1.2.3.256",
		"1.2.3.1000",
		"1.2.3.0004",
		"",
		"...",
	};

	/// <summary>Addresses with the value of the 32-bit number the reader gives.</summary>
	public static TheoryData<string, uint> Addresses => new()
	{
		{ "0.0.0.0", 0x00000000u },
		{ "255.255.255.255", 0xFFFFFFFFu },
		{ "192.0.2.1", 0xC0000201u },
		{ "10.0.0.10", 0x0A00000Au },
		{ "1.2.3.4", 0x01020304u },
		{ "100.200.250.9", 0x64C8FA09u },
	};

	/// <summary>An address reads to its 32-bit value with the first octet in the high byte.</summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The value.</param>
	[Theory]
	[MemberData(nameof(Addresses))]
	public void TryParse_ValidAddress_ReturnsTheValue(string text, uint expected)
	{
		// Arrange & Act
		bool parsed = Ipv4Text.TryParse(text, out uint value);

		// Assert
		Assert.True(parsed);
		Assert.Equal(expected, value);
	}

	/// <summary>A shorthand, a single number, a foreign digit or any extra character is refused, and the value is zero.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(Shorthands))]
	public void TryParse_ShorthandOrForeignShape_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = Ipv4Text.TryParse(text, out uint value);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0u, value);
	}

	/// <summary>The writer gives back the text of every address it reads, byte for byte.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The value.</param>
	[Theory]
	[MemberData(nameof(Addresses))]
	public void Format_ValidAddress_WritesTheDottedQuad(string text, uint value)
	{
		// Arrange
		Span<char> buffer = stackalloc char[Ipv4Text.MAX_LENGTH];

		// Act
		int length = Ipv4Text.Format(value, buffer);

		// Assert
		Assert.Equal(text, new string(buffer[..length]));
	}

	/// <summary>The reader accepts exactly the texts of the dotted-quad shape with octets up to 255, on random texts of the digit-and-dot alphabet.</summary>
	[Fact]
	public void TryParse_RandomTexts_AgreeWithTheShapeOfTheType()
	{
		// Arrange
		Regex shape = new(@"\A(0|[1-9][0-9]{0,2})(\.(0|[1-9][0-9]{0,2})){3}\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
		Random random = new(20_240_608);
		const string ALPHABET = "0123456789.";
		Span<char> buffer = stackalloc char[Ipv4Text.MAX_LENGTH];

		for (int round = 0; round < 30_000; round++)
		{
			string text = random.Next(3) == 0 ? RandomText(random, ALPHABET, 17) : RandomQuad(random);

			// Act
			bool parsed = Ipv4Text.TryParse(text, out uint value);

			// Assert
			bool expected = shape.IsMatch(text) && text.Split('.').All(static octet => int.Parse(octet, CultureInfo.InvariantCulture) <= 255);
			Assert.Equal(expected, parsed);
			if (parsed)
			{
				Assert.Equal(text, new string(buffer[..Ipv4Text.Format(value, buffer)]));
			}
		}
	}

	private static string RandomText(Random random, string alphabet, int maxLength)
	{
		char[] chars = new char[random.Next(0, maxLength)];
		for (int i = 0; i < chars.Length; i++)
		{
			chars[i] = alphabet[random.Next(alphabet.Length)];
		}

		return new string(chars);
	}

	private static string RandomQuad(Random random)
	{
		string[] octets = new string[4];
		for (int i = 0; i < octets.Length; i++)
		{
			int number = random.Next(0, 300);
			octets[i] = random.Next(6) == 0 ? "0" + number.ToString(CultureInfo.InvariantCulture) : number.ToString(CultureInfo.InvariantCulture);
		}

		return string.Join('.', octets);
	}
}
