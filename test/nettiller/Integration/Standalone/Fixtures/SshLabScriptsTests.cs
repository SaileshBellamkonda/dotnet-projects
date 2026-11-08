// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Hermetic tests of <see cref="SshLabScripts"/>, the pure half of the lab: the scripts the Docker-backed rows run and the parsers of what comes back. A script that is wrong would not fail here
/// (only a container can run it), but the quoting, the file shapes and the refusals of bad input are all decided in this class, so they are pinned without Docker.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshLabScriptsTests
{
	private const string FINGERPRINT = "ZyXwVuTsRqPoNmLkJiHgFeDcBa0123456789ABCDEFG";

	private const string SHADOW = "root:*::0:::::\nnt:$6$salt$hash:20735:0:99999:7:::\nnobody:*:20000:0:99999:7:::\n";

	#region Quote

	/// <summary>Verifies that a value is single-quoted and that an embedded single quote is closed, escaped and reopened, so no value can end the quoting.</summary>
	[Theory]
	[InlineData("plain", "'plain'")]
	[InlineData("", "''")]
	[InlineData("it's", "'it'\\''s'")]
	[InlineData("a b; rm -rf /", "'a b; rm -rf /'")]
	[InlineData("$(id)", "'$(id)'")]
	public void Quote_WrapsTheValueInSingleQuotes(string value, string expected) => Assert.Equal(expected, SshLabScripts.Quote(value));

	#endregion

	#region ParseFingerprint

	/// <summary>Verifies that the fingerprint is taken out of the line <c>ssh-keygen -l</c> prints, from either a key file or a key scan.</summary>
	[Theory]
	[InlineData($"256 SHA256:{FINGERPRINT} root@host (ED25519)")]
	[InlineData($"256 SHA256:{FINGERPRINT} 127.0.0.1 (ED25519)\n")]
	[InlineData($"\r\n256 SHA256:{FINGERPRINT} no comment (ED25519)\r\n")]
	public void ParseFingerprint_FindsTheSha256FingerprintInTheOutputOfSshKeygen(string output) => Assert.Equal(FINGERPRINT, SshLabScripts.ParseFingerprint(output));

	/// <summary>Verifies that the first fingerprint wins when the output holds several, and that output without one is <see langword="null"/> and not an exception.</summary>
	[Fact]
	public void ParseFingerprint_TakesTheFirstFingerprint_AndReturnsNullWhenThereIsNone()
	{
		// Arrange
		string two = $"256 SHA256:{FINGERPRINT} a (ED25519)\n3072 SHA256:{new string('B', 43)} b (RSA)\n";

		// Act / Assert
		Assert.Equal(FINGERPRINT, SshLabScripts.ParseFingerprint(two));
		Assert.Null(SshLabScripts.ParseFingerprint("not a key"));
		Assert.Null(SshLabScripts.ParseFingerprint("256 SHA256:tooShort root@host (ED25519)"));
		Assert.Null(SshLabScripts.ParseFingerprint(""));
		Assert.Null(SshLabScripts.ParseFingerprint(null));
	}

	#endregion

	#region ComposeSshdConfig

	/// <summary>Verifies that the directives come before the original text, because sshd keeps the first value of a keyword, and that the original is kept whole.</summary>
	[Fact]
	public void ComposeSshdConfig_PutsTheDirectivesBeforeTheOriginalFile()
	{
		// Arrange
		const string ORIGINAL = "Port 2222\nPasswordAuthentication yes\n";

		// Act
		string composed = SshLabScripts.ComposeSshdConfig(ORIGINAL, ["PasswordAuthentication no", "  UsePAM yes  "]);

		// Assert
		string[] lines = composed.Split('\n', StringSplitOptions.RemoveEmptyEntries);
		Assert.StartsWith("#", lines[0], StringComparison.Ordinal);
		Assert.Equal(["PasswordAuthentication no", "UsePAM yes", "Port 2222", "PasswordAuthentication yes"], lines[1..]);
		Assert.True(composed.IndexOf("PasswordAuthentication no", StringComparison.Ordinal) < composed.IndexOf("PasswordAuthentication yes", StringComparison.Ordinal));
	}

	/// <summary>Verifies that Windows line endings of the original are normalized, that a missing final line break is added, and that no directives still yields a valid file.</summary>
	[Fact]
	public void ComposeSshdConfig_NormalizesLineEndings_AndEndsWithALineBreak()
	{
		// Act
		string composed = SshLabScripts.ComposeSshdConfig("Port 2222\r\nGatewayPorts no", []);

		// Assert
		Assert.DoesNotContain('\r', composed);
		Assert.EndsWith("GatewayPorts no\n", composed, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a directive that is blank or spans more than one line is refused, so a test cannot inject a second directive through one.</summary>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("UsePAM yes\nPermitRootLogin yes")]
	[InlineData("UsePAM yes\rPermitRootLogin yes")]
	public void ComposeSshdConfig_RefusesADirectiveThatIsNotOneLine(string directive) =>
		Assert.Throws<ArgumentException>(() => SshLabScripts.ComposeSshdConfig("Port 2222\n", [directive]));

	#endregion

	#region ExpireShadowEntry

	/// <summary>Verifies that only the "last changed" field of the account becomes <c>0</c> (the password must be changed at the next login) and that every other field and line is untouched.</summary>
	[Fact]
	public void ExpireShadowEntry_SetsTheLastChangedFieldOfTheAccountToZero()
	{
		// Act
		string expired = SshLabScripts.ExpireShadowEntry(SHADOW, "nt");

		// Assert
		Assert.Equal("root:*::0:::::\nnt:$6$salt$hash:0:0:99999:7:::\nnobody:*:20000:0:99999:7:::\n", expired);
	}

	/// <summary>Verifies that an account without a line, and a line that does not have the nine shadow fields, are refused and not silently skipped (the test would then run against an unexpired password).</summary>
	[Fact]
	public void ExpireShadowEntry_RefusesAMissingAccountAndAMalformedLine()
	{
		// Act / Assert
		Assert.Throws<InvalidOperationException>(() => SshLabScripts.ExpireShadowEntry(SHADOW, "ghost"));
		Assert.Throws<InvalidOperationException>(() => SshLabScripts.ExpireShadowEntry("nt:$6$x:20735\n", "nt"));
	}

	#endregion

	#region Scripts

	/// <summary>Verifies the host key rotation script: it removes and regenerates exactly the keys asked for (the RSA key with a modern size), and gives all of them to the account sshd runs as.</summary>
	[Fact]
	public void RotateHostKeysScript_ReplacesExactlyTheKeysAskedFor_AndGivesThemToTheSshdAccount()
	{
		// Act
		string script = SshLabScripts.RotateHostKeysScript(["ed25519", "rsa"]);

		// Assert
		Assert.StartsWith("cd /config/ssh_host_keys && ", script, StringComparison.Ordinal);
		Assert.Contains("rm -f ssh_host_ed25519_key ssh_host_ed25519_key.pub && ssh-keygen -q -t ed25519 -N '' -f ssh_host_ed25519_key", script, StringComparison.Ordinal);
		Assert.Contains("rm -f ssh_host_rsa_key ssh_host_rsa_key.pub && ssh-keygen -q -t rsa -b 2048 -N '' -f ssh_host_rsa_key", script, StringComparison.Ordinal);
		Assert.DoesNotContain("ecdsa", script, StringComparison.Ordinal);
		Assert.EndsWith(" && chown nt:users ssh_host_*", script, StringComparison.Ordinal);
	}

	/// <summary>Verifies that an unknown key type, and an empty list, are refused before they reach a shell.</summary>
	[Fact]
	public void RotateHostKeysScript_RefusesAnUnknownTypeAndAnEmptyList()
	{
		// Act / Assert
		Assert.Throws<ArgumentException>(() => SshLabScripts.RotateHostKeysScript(["ed25519; reboot"]));
		Assert.Throws<ArgumentException>(() => SshLabScripts.RotateHostKeysScript(["dsa"]));
		Assert.Throws<ArgumentException>(() => SshLabScripts.RotateHostKeysScript([]));
	}

	/// <summary>Verifies that the password script hands the whole <c>user:password</c> pair to <c>chpasswd</c> as one quoted word, so a password with a quote or a space cannot break out of it.</summary>
	[Fact]
	public void SetPasswordScript_QuotesThePasswordAsOneWord() =>
		Assert.Equal("printf '%s\\n' 'nt:it'\\''s a $(pass)' | chpasswd", SshLabScripts.SetPasswordScript("it's a $(pass)"));

	/// <summary>Verifies the key generation script: key type and size, the PEM switch, the quoted passphrase, the authorization of the public half with the owner and modes sshd's StrictModes demands.</summary>
	[Fact]
	public void GenerateClientKeyScript_GeneratesAndAuthorizesTheKey()
	{
		// Act
		string rsa = SshLabScripts.GenerateClientKeyScript("rsa", "pass'phrase", pem: true, "rsa-1");
		string ed25519 = SshLabScripts.GenerateClientKeyScript("ed25519", null, pem: false, "ed25519-2");

		// Assert
		Assert.Contains("ssh-keygen -q -t rsa -b 2048 -m PEM -N 'pass'\\''phrase' -C nt-lab-rsa-1 -f /tmp/nt-lab/keys/rsa-1", rsa, StringComparison.Ordinal);
		Assert.Contains("ssh-keygen -q -t ed25519 -N '' -C nt-lab-ed25519-2 -f /tmp/nt-lab/keys/ed25519-2 ", ed25519, StringComparison.Ordinal);
		Assert.DoesNotContain("-m PEM", ed25519, StringComparison.Ordinal);
		Assert.Contains("cat /tmp/nt-lab/keys/rsa-1.pub >> /config/.ssh/authorized_keys", rsa, StringComparison.Ordinal);
		Assert.Contains("chown nt:users /config/.ssh /config/.ssh/authorized_keys && chmod 700 /config/.ssh && chmod 600 /config/.ssh/authorized_keys", rsa, StringComparison.Ordinal);
		Assert.EndsWith("&& cat /tmp/nt-lab/keys/rsa-1 && echo ---- && cat /tmp/nt-lab/keys/rsa-1.pub && ssh-keygen -lf /tmp/nt-lab/keys/rsa-1.pub", rsa, StringComparison.Ordinal);
	}

	/// <summary>Verifies that an unsupported key type and a key name that is not a plain word are refused.</summary>
	[Theory]
	[InlineData("dsa", "k1")]
	[InlineData("ed25519", "k 1")]
	[InlineData("ed25519", "../k1")]
	[InlineData("ed25519", "")]
	public void GenerateClientKeyScript_RefusesAnUnsupportedTypeAndAnUnsafeName(string type, string name) =>
		Assert.Throws<ArgumentException>(() => SshLabScripts.GenerateClientKeyScript(type, null, pem: false, name));

	#endregion

	#region Pre-authentication hold

	/// <summary>Verifies that the number of unauthenticated connections is read from the process title of the listener, and that a title without it gives nothing.</summary>
	[Theory]
	[InlineData("sshd.pam: /usr/sbin/sshd.pam -D -e -f /config/sshd/sshd_config [listener] 0 of 10-100 startups", 0)]
	[InlineData("sshd.pam: /usr/sbin/sshd.pam -D -e [listener] 1 of 1-1 startups \n", 1)]
	[InlineData("[listener] 12 of 10-100 startups", 12)]
	public void ParsePendingStartups_ReadsTheCountFromTheTitleOfTheListener(string title, int expected) => Assert.Equal(expected, SshLabScripts.ParsePendingStartups(title));

	/// <summary>Verifies that a title that is not the listener's is not read as a count.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("sshd-session.pam: [accepted]")]
	[InlineData("sshd.pam: /usr/sbin/sshd.pam -D [listener] 0 of unlimited startups")]
	public void ParsePendingStartups_GivesNothingForATitleWithoutACount(string? title) => Assert.Null(SshLabScripts.ParsePendingStartups(title));

	/// <summary>
	/// Verifies the shape of the hold and release scripts: the held connection is one detached pipeline with its output discarded (the exec returns at once), and the release patterns are anchored, so they
	/// cannot match the shell that runs them or any other process of the container.
	/// </summary>
	[Fact]
	public void HoldAndReleaseScripts_AreDetachedAndAnchored()
	{
		// Act
		string hold = SshLabScripts.HoldPreAuthConnectionScript();
		string release = SshLabScripts.ReleasePreAuthConnectionsScript();

		// Assert
		Assert.Equal("( sleep 300 | nc 127.0.0.1 2222 ) >/dev/null 2>&1 &", hold);
		Assert.Equal("pkill -f '^nc 127\\.0\\.0\\.1 2222$'; pkill -f '^sleep 300$'; true", release);
		Assert.Equal("tr '\\0' ' ' < /proc/$(cat /config/sshd.pid)/cmdline", SshLabScripts.ReadListenerTitleScript());
	}

	#endregion

	#region ParseGeneratedKey

	/// <summary>Verifies that the output of the key generation script splits into the private key (whole, with a final line break), the public key line and the fingerprint.</summary>
	[Fact]
	public void ParseGeneratedKey_SplitsTheOutputOfTheScript()
	{
		// Arrange
		string output = "-----BEGIN OPENSSH PRIVATE KEY-----\nb3Blbg==\n-----END OPENSSH PRIVATE KEY-----\n----\nssh-ed25519 AAAAC3Nza nt-lab-k\n" + $"256 SHA256:{FINGERPRINT} nt-lab-k (ED25519)\n";

		// Act
		(string privateKey, string publicKey, string fingerprint) = SshLabScripts.ParseGeneratedKey(output);

		// Assert
		Assert.Equal("-----BEGIN OPENSSH PRIVATE KEY-----\nb3Blbg==\n-----END OPENSSH PRIVATE KEY-----\n", privateKey);
		Assert.Equal("ssh-ed25519 AAAAC3Nza nt-lab-k", publicKey);
		Assert.Equal(FINGERPRINT, fingerprint);
	}

	/// <summary>Verifies that output without the separator, or without a fingerprint, is a failure and not a half-filled key.</summary>
	[Fact]
	public void ParseGeneratedKey_RefusesOutputThatIsNotWhatTheScriptPrints()
	{
		// Act / Assert
		Assert.Throws<InvalidOperationException>(() => SshLabScripts.ParseGeneratedKey("-----BEGIN OPENSSH PRIVATE KEY-----\n"));
		Assert.Throws<InvalidOperationException>(() => SshLabScripts.ParseGeneratedKey("key\n----\nssh-ed25519 AAAA nt-lab-k\n"));
	}

	#endregion
}
