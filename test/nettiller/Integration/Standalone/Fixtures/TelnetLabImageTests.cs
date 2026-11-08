// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Hermetic tests of <see cref="TelnetLabImage"/>, the pure half of the real Telnet server of the lab rows: the shape of the build context (line endings, ports, what runs on which port, no baked-in credential),
/// the tag derived from it, and the properties of the login program that the Telnet rows rely on to be deterministic. The program itself only runs in a container, so what is pinned here is its text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelnetLabImageTests
{
	#region Build context

	/// <summary>Verifies that the Dockerfile and the login program use line feeds only: a carriage return in a shell script breaks its first line, and in a Dockerfile it ends up in a command.</summary>
	[Fact]
	public void BuildContext_UsesLineFeedsOnly()
	{
		// Assert
		Assert.DoesNotContain('\r', TelnetLabImage.Dockerfile);
		Assert.DoesNotContain('\r', TelnetLabImage.LoginScript);
		Assert.StartsWith("#!/bin/sh\n", TelnetLabImage.LoginScript, StringComparison.Ordinal);
	}

	/// <summary>Verifies that the three ports are distinct, exposed by the image, and served by three <c>telnetd</c> instances: the two logins by the login program and the raw one by the shell directly.</summary>
	[Fact]
	public void Dockerfile_ServesTheLoginTheGappedLoginAndTheRawShellOnTheirOwnPorts()
	{
		// Arrange
		string dockerfile = TelnetLabImage.Dockerfile;

		// Assert
		Assert.Equal(3, ((int[])[TelnetLabImage.LOGIN_PORT, TelnetLabImage.RAW_PORT, TelnetLabImage.GAPPED_PORT]).Distinct().Count());
		Assert.Contains("EXPOSE 2323 2324 2325\n", dockerfile, StringComparison.Ordinal);
		Assert.Contains("telnetd -F -p 2323 -l /usr/local/bin/nt-login &", dockerfile, StringComparison.Ordinal);
		Assert.Contains("NT_LOGIN_GAP=1.5 telnetd -F -p 2325 -l /usr/local/bin/nt-login &", dockerfile, StringComparison.Ordinal);
		Assert.Contains("ENV=/etc/profile.d/nt.sh exec telnetd -F -p 2324 -l /usr/bin/dash", dockerfile, StringComparison.Ordinal);

		// The pause belongs to the gapped instance alone.
		Assert.Equal(1, Count(dockerfile, "NT_LOGIN_GAP"));
	}

	/// <summary>Verifies that no credential is baked into the image: the account is created without a password and the test sets one at run time.</summary>
	[Fact]
	public void Dockerfile_BakesNoCredentialIntoTheImage()
	{
		// Assert
		Assert.Contains("adduser -D -s /usr/bin/dash nt", TelnetLabImage.Dockerfile, StringComparison.Ordinal);
		Assert.DoesNotContain("chpasswd", TelnetLabImage.Dockerfile, StringComparison.Ordinal);
		Assert.DoesNotContain("passwd", TelnetLabImage.Dockerfile.Replace("/etc/profile.d", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
		Assert.Contains("PS1=\"router# \"", TelnetLabImage.Dockerfile, StringComparison.Ordinal);
	}

	#endregion

	#region Tag

	/// <summary>Verifies that the tag is the first twelve hex digits of the hash of the whole build context, so editing either the Dockerfile or the login program names a new image.</summary>
	[Fact]
	public void Tag_IsTheHashOfTheDockerfileAndTheLoginProgram()
	{
		// Arrange
		string Hash(string dockerfile, string login) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(dockerfile + "\0" + login)))[..12];

		// Assert
		Assert.Equal("nt-it-telnet:" + Hash(TelnetLabImage.Dockerfile, TelnetLabImage.LoginScript), TelnetLabImage.Tag);
		Assert.Matches("^nt-it-telnet:[0-9a-f]{12}$", TelnetLabImage.Tag);
		Assert.NotEqual(Hash(TelnetLabImage.Dockerfile, TelnetLabImage.LoginScript), Hash(TelnetLabImage.Dockerfile, TelnetLabImage.LoginScript + "# edited\n"));
		Assert.NotEqual(Hash(TelnetLabImage.Dockerfile, TelnetLabImage.LoginScript), Hash(TelnetLabImage.Dockerfile + "# edited\n", TelnetLabImage.LoginScript));
	}

	#endregion

	#region Login program

	/// <summary>
	/// Verifies the properties of the login program that make the Telnet rows deterministic: the terminal echo is off before the first prompt (so the user name is never echoed back), blank lines before the user
	/// name are ignored, the user name is shown only in the pausing mode, the password is read only after its prompt, and the shell starts with the echo on.
	/// </summary>
	[Fact]
	public void LoginScript_TurnsEchoOffFirstAndShowsTheUserNameOnlyInThePausingMode()
	{
		// Arrange
		string script = TelnetLabImage.LoginScript;
		int echoOff = script.IndexOf("stty -echo", StringComparison.Ordinal);
		int firstPrompt = script.IndexOf("printf '%s login: '", StringComparison.Ordinal);
		int gapBranch = script.IndexOf("if [ -n \"$NT_LOGIN_GAP\" ]", StringComparison.Ordinal);
		int echoOfUser = script.IndexOf("printf '%s\\n' \"$user\"", StringComparison.Ordinal);
		int passwordPrompt = script.IndexOf("printf 'Password: '", StringComparison.Ordinal);
		int passwordRead = script.IndexOf("read -r pass", StringComparison.Ordinal);
		int echoOn = script.IndexOf("stty echo\n", StringComparison.Ordinal);
		int shell = script.IndexOf("exec login -f", StringComparison.Ordinal);

		// Assert
		Assert.InRange(echoOff, 0, firstPrompt - 1);
		Assert.Contains("while [ -z \"$user\" ]; do", script, StringComparison.Ordinal);
		Assert.InRange(echoOfUser, gapBranch + 1, passwordPrompt - 1);
		Assert.Equal(1, Count(script, "printf '%s\\n' \"$user\""));
		Assert.InRange(passwordRead, passwordPrompt + 1, int.MaxValue);
		Assert.InRange(echoOn, passwordRead + 1, shell - 1);
	}

	/// <summary>Verifies that the password is checked against the sha512 hash in <c>/etc/shadow</c> (a real account, not a constant in the script), with three attempts and a pause after each wrong one.</summary>
	[Fact]
	public void LoginScript_ChecksTheShadowHashAndAllowsThreeAttempts()
	{
		// Arrange
		string script = TelnetLabImage.LoginScript;

		// Assert
		Assert.Contains("/etc/shadow", script, StringComparison.Ordinal);
		Assert.Contains("'$6$'*)", script, StringComparison.Ordinal);
		Assert.Contains("mkpasswd -m sha512 -S \"$salt\" \"$pass\"", script, StringComparison.Ordinal);
		Assert.Contains("while [ \"$attempts\" -lt 3 ]", script, StringComparison.Ordinal);
		Assert.Matches(@"sleep 1\s+printf '\\nLogin incorrect\\n\\n'", script);
		Assert.DoesNotContain("Secret", script, StringComparison.OrdinalIgnoreCase);
	}

	private static int Count(string text, string part)
	{
		int count = 0;
		for (int index = text.IndexOf(part, StringComparison.Ordinal); index >= 0; index = text.IndexOf(part, index + part.Length, StringComparison.Ordinal))
		{
			count++;
		}

		return count;
	}

	#endregion
}
