// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Tests of <see cref="EnterSequenceText"/>, the one rule for the text of an Enter sequence, and of the two places that apply it to characters: the terminal of a platform description and the options of a connection.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EnterSequenceTextTests
{
	private const string REFUSED_VALUE = "zz-never-repeated";

	/// <summary>
	/// Verifies that the characters themselves and each name, in any case and with white space around it, read as the characters of the sequence.
	/// </summary>
	/// <param name="text">The text of a setting.</param>
	/// <param name="expected">The characters.</param>
	[Theory]
	[InlineData("\r", "\r")]
	[InlineData("\n", "\n")]
	[InlineData("\r\n", "\r\n")]
	[InlineData("\n\r", "\n\r")]
	[InlineData("CR", "\r")]
	[InlineData("cr", "\r")]
	[InlineData("Lf", "\n")]
	[InlineData("CRLF", "\r\n")]
	[InlineData("crlf", "\r\n")]
	[InlineData("  CrLf ", "\r\n")]
	public void TryParse_WithAValidText_ReturnsTheCharacters(string text, string expected)
	{
		// Act
		bool valid = EnterSequenceText.TryParse(text, out string? sequence, out string? problem);

		// Assert
		Assert.True(valid);
		Assert.Equal(expected, sequence);
		Assert.Null(problem);
		Assert.Equal(expected, EnterSequenceText.Parse(text, "setting"));
	}

	/// <summary>
	/// Verifies that an empty text, a sequence of more than two characters, another character, the two characters of an escape written as text, and an unknown name are refused with a fixed text.
	/// </summary>
	/// <param name="text">The text of a setting.</param>
	/// <param name="message">The fixed refusal.</param>
	[Theory]
	[InlineData(null, EnterSequenceText.EMPTY_MESSAGE)]
	[InlineData("", EnterSequenceText.EMPTY_MESSAGE)]
	[InlineData(" ", EnterSequenceText.INVALID_MESSAGE)]
	[InlineData("\r\n\r", EnterSequenceText.INVALID_MESSAGE)]
	[InlineData("\n\n\n", EnterSequenceText.INVALID_MESSAGE)]
	[InlineData("\r ", EnterSequenceText.INVALID_MESSAGE)]
	[InlineData("\t", EnterSequenceText.INVALID_MESSAGE)]
	[InlineData("\\r", EnterSequenceText.INVALID_MESSAGE)]
	[InlineData("LFCR", EnterSequenceText.INVALID_MESSAGE)]
	[InlineData("CR LF", EnterSequenceText.INVALID_MESSAGE)]
	[InlineData(REFUSED_VALUE, EnterSequenceText.INVALID_MESSAGE)]
	public void TryParse_WithAnInvalidText_IsRefusedWithAFixedText(string? text, string message)
	{
		// Act
		bool valid = EnterSequenceText.TryParse(text, out string? sequence, out string? problem);

		// Assert
		Assert.False(valid);
		Assert.Null(sequence);
		Assert.Equal(message, problem);
	}

	/// <summary>
	/// Verifies that the parse throws the fixed text with the name of the parameter, and that the text never holds the refused value.
	/// </summary>
	[Fact]
	public void Parse_WithAnInvalidText_ThrowsWithoutRepeatingTheValue()
	{
		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(static () => EnterSequenceText.Parse(REFUSED_VALUE, "setting"));

		// Assert
		Assert.Equal("setting", failure.ParamName);
		Assert.DoesNotContain(REFUSED_VALUE, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the check of a sequence made in code takes the characters only, so a name is refused there.
	/// </summary>
	/// <param name="text">The sequence.</param>
	/// <param name="valid">Whether it is accepted.</param>
	[Theory]
	[InlineData("\r", true)]
	[InlineData("\n", true)]
	[InlineData("\r\n", true)]
	[InlineData("CR", false)]
	[InlineData("", false)]
	[InlineData("\r\n\r", false)]
	[InlineData(null, false)]
	public void RequireCharacters_AcceptsTheCharactersOnly(string? text, bool valid)
	{
		// Act
		Exception? failure = Record.Exception(() => EnterSequenceText.RequireCharacters(text, "sequence"));

		// Assert
		Assert.Equal(valid, EnterSequenceText.IsCharacters(text));
		if (valid)
		{
			Assert.Null(failure);
		}
		else
		{
			Assert.Equal("sequence", Assert.IsType<ArgumentException>(failure).ParamName);
		}
	}

	/// <summary>
	/// Verifies that the description of a platform accepts a carriage return, a line feed and both, and reports a sequence that is empty, too long or made of other characters at the path of the property.
	/// </summary>
	/// <param name="sequence">The Enter sequence of the terminal.</param>
	/// <param name="valid">Whether the description is valid.</param>
	[Theory]
	[InlineData("\r", true)]
	[InlineData("\n", true)]
	[InlineData("\r\n", true)]
	[InlineData("", false)]
	[InlineData("\r\n\r\n", false)]
	[InlineData("x", false)]
	[InlineData("CR", false)]
	public void TerminalSpec_Validate_AppliesTheRule(string sequence, bool valid)
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "acme_os", Terminal = new TerminalSpec { EnterSequence = sequence } };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal(valid, !violations.Any(static violation => violation.Path == "Terminal.EnterSequence"));
	}

	/// <summary>
	/// Verifies that the connection options take the characters of the sequence at the assignment, refuse a name or another text with the fixed text, and accept none.
	/// </summary>
	[Fact]
	public void DeviceConnectionOptions_EnterSequence_TakesTheCharactersOnly()
	{
		// Act
		DeviceConnectionOptions none = new() { Host = "h", Port = 22, DeviceType = "linux" };
		DeviceConnectionOptions cr = new() { Host = "h", Port = 22, DeviceType = "linux", EnterSequence = "\r" };
		ArgumentException name = Assert.Throws<ArgumentException>(static () => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "linux", EnterSequence = "CR" });
		ArgumentException empty = Assert.Throws<ArgumentException>(static () => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "linux", EnterSequence = string.Empty });

		// Assert
		Assert.Null(none.EnterSequence);
		Assert.Equal("\r", cr.EnterSequence);
		Assert.Equal(EnterSequenceText.CHARACTERS_MESSAGE, name.Message[..EnterSequenceText.CHARACTERS_MESSAGE.Length]);
		Assert.Equal(EnterSequenceText.CHARACTERS_MESSAGE, empty.Message[..EnterSequenceText.CHARACTERS_MESSAGE.Length]);
	}
}
