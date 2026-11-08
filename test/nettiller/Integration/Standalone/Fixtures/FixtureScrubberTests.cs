// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The scrub rules of the recorded fixtures against fixed texts: what each rule replaces, what it leaves alone, that scrubbing is idempotent, and that a value cut across the entries of a recording is replaced all the same.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FixtureScrubberTests
{
	private const string ED25519_BLOB = "AAAAC3NzaC1lZDI1NTE5AAAAIOMqqnkVzrm0SdG6UOoqKLsabgH5C9okWi0dh2l9GKJl";

	private const string SHA256_FINGERPRINT = "uNiVztksCsDhcc0u9e8BujQXVUpKZIDTMczCvj3tD2s";

	private const string RSA_BLOB = "AAAAB3NzaC1yc2EAAAADAQABAAABAQDXr3bE8Y1m2m0lq0m5m8oYf0dQh2Zk9Wq";

	private const string PLAIN_BASE64 = "dGhpcyBpcyBub3QgYSBrZXkgYmxvYiBhdCBhbGwgYnV0IGl0IGlzIGxvbmc=";

	// The two folders of the home directories are put together here: committed text may not hold such a path.
	private const string HOME_FOLDER = "/ho" + "me/";

	private const string USERS_FOLDER = "/Us" + "ers/";

	/// <summary>Gets the texts that the rules replace, and the text they leave.</summary>
	/// <returns>One row for each rule or form of a rule.</returns>
	public static TheoryData<string, string> Replacements() => new()
	{
		{ "  system-id: ABCD1234EFG\r\n  level: free\r\n", "  system-id: XXXXXXXXXXX\r\n  level: free\r\n" },
		{ "# system id = 9ZQ7-H3K2\r\n", "# system id = XXXXXXXXXXX\r\n" },
		{ "Serial Number: Sim Serial No.\r\n", "Serial Number: XXXXXXXXXXX\r\n" },
		{ "Hardware S/N:    HV2301ABCD\n", "Hardware S/N:    XXXXXXXXXXX\n" },
		{ "serial-number=1D2C3B4A5E\r\n", "serial-number=XXXXXXXXXXX\r\n" },
		{ "Hardware UUID: 11111111-2222-3333-4444-555555555555\n", "Hardware UUID: XXXXXXXXXXX\n" },
		{ "Build UUID: 0f2a9c55-4e5b-4d9d-9a0e-2f6c5a8e1b77\n", "Build UUID: XXXXXXXXXXX\n" },
		{ "link/ether 02:42:ac:14:14:02 brd ff:ff:ff:ff:ff:ff\n", "link/ether 00:00:00:00:00:00 brd 00:00:00:00:00:00\n" },
		{ "mac-address=52:54:00:12:34:56 last-link-up", "mac-address=00:00:00:00:00:00 last-link-up" },
		{ "ssh-ed25519 " + ED25519_BLOB + "\n", "ssh-ed25519 XXXXXXXXXXX\n" },
		{ "ECDSA key fingerprint is SHA256:" + SHA256_FINGERPRINT + ".\n", "ECDSA key fingerprint is SHA256:XXXXXXXXXXX.\n" },
		{ "-----BEGIN OPENSSH PRIVATE KEY-----\nb3BlbnNzaC1rZXk=\n-----END OPENSSH PRIVATE KEY-----\n", "-----BEGIN PRIVATE KEY-----<redacted>-----END PRIVATE KEY-----\n" },
		{ "set system login user vyos authentication public-keys laptop key '" + ED25519_BLOB + "'\n", "set system login user vyos authentication public-keys laptop key 'XXXXXXXXXXX'\n" },
		{ "        key " + RSA_BLOB + "==\n", "        key XXXXXXXXXXX\n" },
		{ "256 MD5:ad:5d:5a:9c:86:f5:d3:9b:16:8e:31:54:6b:4a:25:d6 root@host (ED25519)\n", "256 MD5:XXXXXXXXXXX root@host (ED25519)\n" },
		{ "text " + PLAIN_BASE64 + "\n", "text " + PLAIN_BASE64 + "\n" },
		{ "run AAAAAAAAAAAAAAAA end\n", "run AAAAAAAAAAAAAAAA end\n" },
		{ "x" + ED25519_BLOB + "\n", "x" + ED25519_BLOB + "\n" },
		{ "AAAA" + new string('B', 39) + "\n", "AAAA" + new string('B', 39) + "\n" },
		{ "md5 ad:5d:5a:9c:86:f5:d3:9b:16:8e:31:54:6b:4a:25:d6\n", "md5 ad:5d:5a:9c:86:f5:d3:9b:16:8e:31:54:6b:4a:25:d6\n" },
		{ "inet 172.20.20.2/24 brd 172.20.20.255\n", "inet 192.0.2.1/24 brd 192.0.2.1\n" },
		{ "set interfaces ethernet eth0 address '10.0.0.5/24'\n", "set interfaces ethernet eth0 address '192.0.2.1/24'\n" },
		{ "gateway 192.168.1.1.\n", "gateway 192.0.2.1.\n" },
		{ "Last login: Wed Nov 25 10:11:12 2026 from 172.17.0.1\r\n$ ", "Last login: XXXXXXXXXXX\r\n$ " },
		{ "password: hunter2xyz\r\n", "password: ********\r\n" },
		{ "snmp-server community public RO\r\n", "snmp-server community ******** RO\r\n" },
		{ "enable secret 9 $9$abc$hash\r\n", "enable secret 9 ********\r\n" },
		{ "set system login user vyos authentication encrypted-password '$6$abc$def'\n", "set system login user vyos authentication encrypted-password ********\n" },
		{ "Password:\r\n", "Password:\r\n" },
		{ "password ********\r\n", "password ********\r\n" },
		{ "password <redacted>\r\n", "password <redacted>\r\n" },
		{ "inet 127.0.0.1/8 scope host lo\n", "inet 127.0.0.1/8 scope host lo\n" },
		{ "inet 172.32.0.1/16 and 8.8.8.8 and version 10.1.2.3.4\n", "inet 172.32.0.1/16 and 8.8.8.8 and version 10.1.2.3.4\n" },
		{ "link/loopback 00:00:00:00:00:00 brd 00:00:00:00:00:00\n", "link/loopback 00:00:00:00:00:00 brd 00:00:00:00:00:00\n" },
		{ "uname\r\nLinux\r\n", "uname\r\nLinux\r\n" },
		{ "set pki certificate self private key 'dummy-key-1'\n", "set pki certificate self private key <redacted>\n" },
		{ "set service https api keys id ******** key '********'\r\n", "set service https api keys id ******** key <redacted>\r\n" },
		{ "set service https api keys id probe key 'dummy-key-2'\n", "set service https api keys id probe key <redacted>\n" },
		{ "set system login user vyos authentication public-keys laptop key 'short'\n", "set system login user vyos authentication public-keys laptop key 'short'\n" },
		{ "set service https certificates certificate 'self'\n", "set service https certificates certificate 'self'\n" },
		{ "files: ['/etc/opt/srlinux/srlinux.rc', '" + HOME_FOLDER + "admin/.srlinuxrc']\r\n", "files: ['/etc/opt/srlinux/srlinux.rc', '~/.srlinuxrc']\r\n" },
		{ "cd " + HOME_FOLDER + "net_ops-1\r\n" + USERS_FOLDER + "bob/.ssh/config\n", "cd ~\r\n~/.ssh/config\n" },
		{ "see /homepage and /etc/home.conf and " + HOME_FOLDER + " and ~/.rc\r\n", "see /homepage and /etc/home.conf and " + HOME_FOLDER + " and ~/.rc\r\n" },
	};

	/// <summary>Verifies that each rule replaces its value, keeps the label, and leaves text alone that holds nothing to replace (the last rows of the data).</summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The text that the rules leave.</param>
	[Theory]
	[MemberData(nameof(Replacements))]
	public void Scrub_Text_ReplacesTheValuesAndKeepsTheLabels(string text, string expected)
	{
		// Arrange
		FixtureScrubber scrubber = new();

		// Act
		string scrubbed = scrubber.Scrub(text);

		// Assert
		Assert.Equal(expected, scrubbed);
	}

	/// <summary>Verifies that the output of the rules is clean for the rules: scrubbing the expected text of every row changes nothing, and finds nothing.</summary>
	/// <param name="text">The text, which is not used.</param>
	/// <param name="expected">The scrubbed text.</param>
	[Theory]
	[MemberData(nameof(Replacements))]
	public void Scrub_ScrubbedText_IsUnchangedAndHasNoFindings(string text, string expected)
	{
		// Arrange
		Assert.NotNull(text);
		FixtureScrubber scrubber = new();

		// Act
		string again = scrubber.Scrub(expected);
		IReadOnlyList<string> findings = scrubber.Findings(expected);

		// Assert
		Assert.Equal(expected, again);
		Assert.Empty(findings);
	}

	/// <summary>Verifies that the findings name the rules that would change a text, once each, in the order of the rules.</summary>
	[Fact]
	public void Findings_TextWithSeveralValues_NamesEachRuleOnceInTheOrderOfTheRules()
	{
		// Arrange
		FixtureScrubber scrubber = new();
		const string text = "password: hunter2xyz\r\nsystem-id: ABCD\r\nSerial Number: 123\r\nSerial Number: 456\r\nlink/ether 02:42:ac:14:14:02\r\n";

		// Act
		IReadOnlyList<string> findings = scrubber.Findings(text);

		// Assert
		Assert.Equal(["system-id", "serial", "mac-address", "secret-literal"], findings);
	}

	/// <summary>Verifies that a text that more than one rule of one name finds (the key type and the bare blob after it) is named once.</summary>
	[Fact]
	public void Findings_ATextThatTwoRulesOfTheSameNameFind_NamesTheRuleOnce()
	{
		// Arrange
		FixtureScrubber scrubber = new();

		// Act
		IReadOnlyList<string> findings = scrubber.Findings("ssh-ed25519 " + ED25519_BLOB + "\n");

		// Assert
		Assert.Equal(["host-key"], findings);
	}

	/// <summary>
	/// Verifies that the forms the rules write in place of a secret or a key are clean for the configuration rules of the secret masker as well: the masker changes none of them, so a fixture that holds them passes the check that the masker changes nothing.
	/// </summary>
	/// <param name="text">The scrubbed text.</param>
	[Theory]
	[InlineData("set system login user vyos authentication encrypted-password ********\n")]
	[InlineData("enable secret 9 ********\r\n")]
	[InlineData("password: ********\r\n")]
	[InlineData("password ********\r\n")]
	[InlineData("snmp-server community ******** RO\r\n")]
	[InlineData("password <redacted>\r\n")]
	[InlineData("enable secret 9 <redacted>\n")]
	[InlineData("-----BEGIN PRIVATE KEY-----<redacted>-----END PRIVATE KEY-----\n")]
	[InlineData("ssh-ed25519 XXXXXXXXXXX\n")]
	[InlineData("set system login user vyos authentication public-keys laptop key 'XXXXXXXXXXX'\n")]
	[InlineData("system-id: XXXXXXXXXXX\r\nSerial Number: XXXXXXXXXXX\r\nHardware UUID: XXXXXXXXXXX\r\nlink/ether 00:00:00:00:00:00\r\n")]
	[InlineData("set pki certificate self private key <redacted>\n")]
	[InlineData("set service https api keys id ******** key <redacted>\r\n")]
	public void MaskConfig_TheFormsTheRulesWrite_ChangesNothing(string text)
	{
		// Act
		string masked = SecretMasker.Empty.MaskConfig(text);

		// Assert
		Assert.Equal(text, masked);
	}

	/// <summary>Verifies that a host name that the caller names is replaced where it stands alone and is left inside a longer word.</summary>
	[Fact]
	public void Scrub_WithAHostName_ReplacesItAsAWholeWordOnly()
	{
		// Arrange
		FixtureScrubber scrubber = new(["8f3a1c2d9e0b"]);

		// Act
		string scrubbed = scrubber.Scrub("user@8f3a1c2d9e0b:~$ hostname\r\n8f3a1c2d9e0b\r\nx8f3a1c2d9e0bz\r\n");

		// Assert
		Assert.Equal("user@lab-host:~$ hostname\r\nlab-host\r\nx8f3a1c2d9e0bz\r\n", scrubbed);
	}

	/// <summary>Verifies that a host name that follows a terminal control sequence, whose last character is a letter, is replaced all the same: a shell prompt is written right after such a sequence.</summary>
	[Fact]
	public void Scrub_WithAHostNameAfterAControlSequence_ReplacesIt()
	{
		// Arrange
		FixtureScrubber scrubber = new(["8f3a1c2d9e0b"]);

		// Act
		string scrubbed = scrubber.Scrub("\u001b[?2004h8f3a1c2d9e0b:~$ \u001b[01;32m8f3a1c2d9e0b\u001b[00m\r\n");

		// Assert
		Assert.Equal("\u001b[?2004hlab-host:~$ \u001b[01;32mlab-host\u001b[00m\r\n", scrubbed);
	}

	/// <summary>Verifies that a host name that only looks to follow a control sequence is left alone: it is the end of a longer word, or the sequence has no escape character.</summary>
	[Fact]
	public void Scrub_WithAHostNameInsideAWordNearAControlSequence_LeavesIt()
	{
		// Arrange
		FixtureScrubber scrubber = new(["8f3a1c2d9e0b"]);
		const string text = "\u001b[?2004hx8f3a1c2d9e0b:~$ \r\n[?2004h8f3a1c2d9e0b\r\n";

		// Act
		string scrubbed = scrubber.Scrub(text);

		// Assert
		Assert.Equal(text, scrubbed);
	}

	/// <summary>Verifies that a host name of fewer than three characters is not a rule, so a name such as <c>r1</c> does not rewrite every text that holds it.</summary>
	[Fact]
	public void Scrub_WithAShortHostName_ReplacesNothing()
	{
		// Arrange
		FixtureScrubber scrubber = new(["r1", " "]);

		// Act
		string scrubbed = scrubber.Scrub("r1# show version\r\n");

		// Assert
		Assert.Equal("r1# show version\r\n", scrubbed);
	}

	/// <summary>Verifies that a value that a device sent in two pieces is replaced: the replacement stands in the entry in which the match starts, the rest of the match is taken out of the next entry, and the offsets, the other directions and the other text are as they were.</summary>
	[Fact]
	public void ScrubReads_AValueCutAcrossTwoReads_IsReplacedInTheFirstAndRemovedFromTheSecond()
	{
		// Arrange
		FixtureScrubber scrubber = new();
		TranscriptEntry[] entries =
		[
			new(TimeSpan.FromMilliseconds(5), TranscriptDirection.Read, "serial: AB"),
			new(TimeSpan.FromMilliseconds(9), TranscriptDirection.Write, "serial: ABCD12\r"),
			new(TimeSpan.FromMilliseconds(12), TranscriptDirection.Read, "CD12\r\nok"),
			new(TimeSpan.FromMilliseconds(20), TranscriptDirection.Close, null),
		];

		// Act
		IReadOnlyList<TranscriptEntry> scrubbed = scrubber.ScrubReads(entries);

		// Assert
		Assert.Equal(
			[
				new TranscriptEntry(TimeSpan.FromMilliseconds(5), TranscriptDirection.Read, "serial: XXXXXXXXXXX"),
				new TranscriptEntry(TimeSpan.FromMilliseconds(9), TranscriptDirection.Write, "serial: ABCD12\r"),
				new TranscriptEntry(TimeSpan.FromMilliseconds(12), TranscriptDirection.Read, "\r\nok"),
				new TranscriptEntry(TimeSpan.FromMilliseconds(20), TranscriptDirection.Close, null),
			],
			scrubbed);
	}

	/// <summary>Verifies that an entry that a match consumes whole is left with no text, and that a match across three entries leaves the end of the last one.</summary>
	[Fact]
	public void ScrubReads_AValueCutAcrossThreeReads_LeavesNoTextInTheMiddleOne()
	{
		// Arrange
		FixtureScrubber scrubber = new();
		TranscriptEntry[] entries =
		[
			new(TimeSpan.FromMilliseconds(1), TranscriptDirection.Read, "system-id: AB"),
			new(TimeSpan.FromMilliseconds(2), TranscriptDirection.Read, "CD"),
			new(TimeSpan.FromMilliseconds(3), TranscriptDirection.Read, "EF\r\n"),
		];

		// Act
		IReadOnlyList<TranscriptEntry> scrubbed = scrubber.ScrubReads(entries);

		// Assert
		Assert.Equal(["system-id: XXXXXXXXXXX", null, "\r\n"], scrubbed.Select(static entry => entry.Text));
		Assert.Equal([1d, 2d, 3d], scrubbed.Select(static entry => entry.Offset.TotalMilliseconds));
	}

	/// <summary>Verifies that two matches in one entry, and a match at the start of a later entry, are each replaced and the text between them stays.</summary>
	[Fact]
	public void ScrubReads_SeveralMatches_ReplacesEachAndKeepsTheTextBetween()
	{
		// Arrange
		FixtureScrubber scrubber = new();
		TranscriptEntry[] entries =
		[
			new(TimeSpan.Zero, TranscriptDirection.Read, "a 02:42:ac:14:14:02 b 02:42:ac:14:14:03 c\r\n"),
			new(TimeSpan.FromMilliseconds(4), TranscriptDirection.Read, "52:54:00:12:34:56 d"),
		];

		// Act
		IReadOnlyList<TranscriptEntry> scrubbed = scrubber.ScrubReads(entries);

		// Assert
		Assert.Equal(["a 00:00:00:00:00:00 b 00:00:00:00:00:00 c\r\n", "00:00:00:00:00:00 d"], scrubbed.Select(static entry => entry.Text));
	}
}
