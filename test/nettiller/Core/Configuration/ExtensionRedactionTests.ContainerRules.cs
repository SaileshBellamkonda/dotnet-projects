// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

public sealed partial class ExtensionRedactionTests
{
	#region Rules of one container, over-long lines and control characters

	/// <summary>
	/// Verifies that a rule that was added to one container reaches the clients of that container only.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithARuleOfAnotherContainer_DoesNotApplyIt()
	{
		// Arrange
		ServiceProvider with = Container([PLAIN_LINE], static rules => rules.AddSecretLineRule(new SecretLineRule(@"^alpha (?<secret>\S+)")));
		ServiceProvider without = Container([PLAIN_LINE]);

		// Act
		string masked = await SnapshotTextAsync(with);
		string untouched = await SnapshotTextAsync(without);

		// Assert
		Assert.Equal("alpha <redacted> gamma delta", masked);
		Assert.Equal(PLAIN_LINE, untouched);
	}

	/// <summary>
	/// Verifies that an over-long line that a rule without a group called secret matches is masked whole.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAnOverLongLineThatARuleWithoutAGroupHits_MasksTheWholeLine()
	{
		// Arrange
		ServiceProvider provider = Container(["  acme-badge " + new string('x', 4100), "hostname r1"], static rules => rules.AddSecretLineRule(new SecretLineRule(@"^\s*acme-badge ")));

		// Act
		string text = await SnapshotTextAsync(provider);

		// Assert
		Assert.Equal("  <redacted>\nhostname r1", text);
	}

	/// <summary>
	/// Verifies that a line in which an escape sequence, a backspace or a carriage return splits what a rule looks for is masked whole.
	/// </summary>
	/// <param name="line">The line: what a rule looks for shows in one form of it only, or the line moves the cursor.</param>
	[Theory]
	[InlineData("ac\u001b[0mme VALUEA")]
	[InlineData("acme\b VALUEB")]
	[InlineData("acme VALUEC  QQQQ\b\b\b\b")]
	[InlineData("acmx VALUED\b\b\b\b\b\b\b\be")]
	[InlineData("zzzz VALUEF\racme")]
	public void Redact_OfALineThatControlCharactersSplit_MasksTheWholeLine(string line)
	{
		// Arrange
		ConfigRedaction redaction = new(expressions: [new Regex(@"^acme (?<secret>\S+)\s*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);

		// Act
		string redacted = redaction.Redact("hostname r1\n" + line + "\nend", null);

		// Assert
		Assert.Equal("hostname r1\n<redacted>\nend", redacted);
	}

	/// <summary>
	/// Verifies that a line that holds control characters and a secret is masked whole, because what a reader sees is judged from the line as it was given.
	/// </summary>
	[Fact]
	public void Redact_OfALineWithASecretAndControlCharacters_MasksTheWholeLine()
	{
		// Arrange
		ConfigRedaction redaction = new(expressions: [new Regex(@"^beta (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);

		// Act
		string redacted = redaction.Redact("beta VALUEK \u001b[0m\r\nend", null);

		// Assert
		Assert.Equal("<redacted>\r\nend", redacted);
	}

	/// <summary>
	/// Verifies that a line in which masking takes a control sequence away is masked whole, with the output switch off and on, so that a mask that swallowed the sequence cannot leave the value beside it.
	/// </summary>
	/// <param name="line">The line: a rule takes the sequence, or part of it, for the value.</param>
	[Theory]
	[InlineData("password \u001b[5G S3cretQ")]
	[InlineData("password \u001b[5G")]
	public void Redact_OfALineWhoseMaskTakesASequenceAway_MasksTheWholeLine(string line)
	{
		// Arrange
		string text = "hostname r1\n" + line + "\nend";

		// Act
		string redacted = ConfigRedactor.Redact(text);
		string masked = SecretMasker.Empty.MaskConfig(text);
		string output = ConfigRedaction.Default.RedactOutput(text);

		// Assert
		Assert.Equal("hostname r1\n<redacted>\nend", redacted);
		Assert.Equal("hostname r1\n<redacted>\nend", masked);
		Assert.Equal("hostname r1\n<redacted>\nend", output);
	}

	/// <summary>
	/// Verifies that a line without control characters keeps its mask only, beside a line that holds some.
	/// </summary>
	[Fact]
	public void Redact_OfAPlainSecretLineBesideAControlledOne_KeepsItsMask()
	{
		// Arrange
		const string TEXT = "\u001b[1mhostname r1\u001b[0m\r\nenable secret 5 HIDDENVALUE\r\nend";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Equal("\u001b[1mhostname r1\u001b[0m\r\nenable secret 5 <redacted>\r\nend", redacted);
	}

	/// <summary>
	/// Verifies that the lines of a private key whose header a colour sequence splits are masked, although they hold no control character themselves.
	/// </summary>
	[Fact]
	public void Redact_OfAKeyWhoseHeaderASequenceSplits_MasksItsLines()
	{
		// Arrange
		const string TEXT = "-----BEGIN RSA PRIV\u001b[0mATE KEY-----\nHIDDENKEYBODY\n-----END RSA PRIVATE KEY-----\nend";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.DoesNotContain("HIDDENKEYBODY", redacted, StringComparison.Ordinal);
		Assert.EndsWith("\nend", redacted, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that command output keeps a line with a sequence that can only change how text looks, and masks a line with any other sequence or character that can move, remove or reorder text, while the static redactor keeps both.
	/// </summary>
	/// <param name="line">The line, which holds no secret.</param>
	/// <param name="kept">Whether command output keeps the line.</param>
	[Theory]
	[InlineData("ab\u001b[1;31mcd\u001b[0m", true)]
	[InlineData("ab\u001b[38:5:1mcd\u001b[m", true)]
	[InlineData("ab\u001b[?2004hcd\u001b[?2004l", true)]
	[InlineData("ab\u001b[?25l\u001b[?1;12hcd", true)]
	[InlineData("ab\tcd", true)]
	[InlineData("ab\rcd", true)]
	[InlineData("ab\u001b[?7lcd", false)]
	[InlineData("ab\u001b[?2004;7hcd", false)]
	[InlineData("ab\u001b[?1049hcd", false)]
	[InlineData("ab\u001b[4hcd", false)]
	[InlineData("ab\u001b[Kcd", false)]
	[InlineData("ab\u001b[>4mcd", false)]
	[InlineData("ab\u001b7cd", false)]
	[InlineData("ab\u001bMcd", false)]
	[InlineData("ab\u001b]0;title\u0007cd", false)]
	[InlineData("abcd\u001b", false)]
	[InlineData("abcd\u001b[3", false)]
	[InlineData("ab\bcd", false)]
	[InlineData("ab\u007fcd", false)]
	[InlineData("ab\u009b5Gcd", false)]
	[InlineData("ab\u000fcd", false)]
	public void RedactOutput_KeepsOnlyALineWhoseSequencesCannotRewriteIt(string line, bool kept)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string text = "hostname r1\n" + line + "\nend";

		// Act
		string output = ConfigRedaction.Default.RedactOutput(text);
		string untied = ConfigRedactor.Redact(text);

		// Assert
		Assert.Equal(kept ? text : "hostname r1\n<redacted>\nend", output);
		Assert.Equal(text, untied);
	}

	/// <summary>
	/// Verifies that a line that a terminal redraws and that hides no secret is left as it is, cursor movement and all, by the static redactor and by <see cref="SecretMasker"/>.
	/// </summary>
	/// <param name="line">A line as a device wrote it.</param>
	[Theory]
	[InlineData("\u001b[0mA:admin@r1#\u001b[11D\u001b[12C\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h")]
	[InlineData("\u001b[?25l\u001b[?7l\u001b[3A\u001b[12D\u001b[0m\u001b[J\u001b[0m\r\r")]
	[InlineData("\u001b[0mA:admin@r1# environment complete-on-space false\u001b[47D\u001b[47C\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h")]
	public void Redact_OfARedrawThatHidesNoSecret_LeavesItAsItIs(string line)
	{
		// Arrange
		string text = "hostname r1\n" + line + "\nend";

		// Act
		string redacted = ConfigRedactor.Redact(text);
		string masked = SecretMasker.Empty.MaskConfig(text);

		// Assert
		Assert.Same(text, redacted);
		Assert.Equal(text, masked);
	}

	/// <summary>
	/// Verifies that a secret whose keyword a colour sequence, a backspace or a carriage return hides from the rules is masked by the static redactor and by <see cref="SecretMasker"/>.
	/// </summary>
	/// <param name="line">The line: only a form of it shows the keyword.</param>
	[Theory]
	[InlineData("ena\u001b[0mble pass\u001b[0mword HIDDENVALUE")]
	[InlineData("snmp-server commux\bnity HIDDENVALUE RO")]
	[InlineData("zzzz-server community HIDDENVALUE RO\rsnmp")]
	public void Redact_OfASecretThatColourOrOverstrikeHides_MasksTheWholeLine(string line)
	{
		// Arrange
		string text = "hostname r1\n" + line + "\nend";

		// Act
		string redacted = ConfigRedactor.Redact(text);
		string masked = SecretMasker.Empty.MaskConfig(text);

		// Assert
		Assert.Equal("hostname r1\n<redacted>\nend", redacted);
		Assert.Equal("hostname r1\n<redacted>\nend", masked);
	}

	/// <summary>
	/// Verifies that a line that moves the cursor and shows no secret in any form is masked in command output only: the redaction of a snapshot and the static redactor keep it.
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("\u001b[0mA:admin@r1#\u001b[11D\u001b[12C")]
	[InlineData("acmx\u001b[1Dxx VALUEE")]
	public void RedactOutput_OfALineThatMovesTheCursor_MasksTheWholeLineThatASnapshotKeeps(string line)
	{
		// Arrange
		ConfigRedaction redaction = new(expressions: [new Regex(@"^acme (?<secret>\S+)\s*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);
		string text = "hostname r1\n" + line + "\nend";

		// Act
		string output = redaction.RedactOutput(text);
		string snapshot = redaction.Redact(text, null);
		string untied = ConfigRedactor.Redact(text);

		// Assert
		Assert.Equal("hostname r1\n<redacted>\nend", output);
		Assert.Same(text, snapshot);
		Assert.Same(text, untied);
	}

	#endregion
}
