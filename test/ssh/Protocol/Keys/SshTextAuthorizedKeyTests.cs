// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The line format of the text <c>authorized_keys</c> file, as the published sshd manual page gives it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshTextAuthorizedKeyTests
{
	private static readonly SshPublicKey _key = KeyFixtures.PublicKey();
	private static readonly string _text = $"{_key.KeyType} {Convert.ToBase64String(_key.Blob.Span)}";

	[Theory]
	[InlineData("", "", null)]
	[InlineData("", " ada@example", "ada@example")]
	[InlineData("", "  two  words ", "two  words")]
	[InlineData("no-pty ", "", null)]
	[InlineData("  ", "\r", null)]
	[Trait("Case", "TC-AUTHKEYS-001")]
	public void Line_GivesItsKeyAndComment(string before, string after, string? comment)
	{
		SshAuthorizedKey? key = Parse(before + _text + after, out string? reason);

		Assert.Null(reason);
		Assert.NotNull(key);
		Assert.Equal(_key.Blob.ToArray(), key.Key.Blob.ToArray());
		Assert.Equal(comment, key.Options.SingleOrDefault(static option => option.Name == "comment").Value);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("# ssh-rsa AAAA")]
	[InlineData("  # indented")]
	[Trait("Case", "TC-AUTHKEYS-001")]
	public void EmptyAndCommentLines_AreSkipped(string line)
	{
		Assert.Null(Parse(line, out string? reason));
		Assert.Null(reason);
	}

	[Theory]
	[InlineData("ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIA==")]
	[InlineData("ssh-dss AAAAB3NzaC1kc3M=")]
	[InlineData("sk-ssh-ed25519@openssh.com AAAAGnNrLXNzaC1lZDI1NTE5QG9wZW5zc2guY29t")]
	[InlineData("no-pty ssh-ed25519 AAAA")]
	[InlineData("example-type AAAADGV4YW1wbGUtdHlwZQ==")]
	[Trait("Case", "TC-AUTHKEYS-002")]
	public void UnsupportedKeyType_SkipsTheLine(string line)
	{
		Assert.Null(Parse(line, out string? reason));
		Assert.Null(reason);
	}

	[Theory]
	[InlineData("ssh-rsa")]
	[InlineData("ssh-rsa !!!!")]
	[InlineData("ssh-rsa AAAAB3NzaC1yc2E=")]
	[InlineData("no-pty")]
	[Trait("Case", "TC-AUTHKEYS-002")]
	public void DamagedKey_IsRejected(string line)
	{
		Assert.Null(Parse(line, out string? reason));
		Assert.NotNull(reason);
	}

	[Theory]
	[InlineData('\t')]
	[InlineData('\r')]
	[Trait("Case", "TC-AUTHKEYS-002")]
	public void BodyWithATabOrACarriageReturnInIt_IsRejected(char inside)
	{
		Assert.Null(Parse(_text.Insert(_text.Length - 8, inside.ToString()), out string? reason));
		Assert.NotNull(reason);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-002")]
	public void KeyTypeThatDoesNotMatchTheBody_IsRejected()
	{
		Assert.Null(Parse("ecdsa-sha2-nistp521 " + _text.Split(' ')[1], out string? reason));
		Assert.NotNull(reason);
	}

	[Theory]
	[InlineData(8192, true)]
	[InlineData(8193, false)]
	[Trait("Case", "TC-AUTHKEYS-002")]
	public void Line_HasAtMost8192Bytes(int length, bool read)
	{
		string line = $"{_text} {new string('c', length - _text.Length - 1)}";

		SshAuthorizedKey? key = Parse(line, out string? reason);

		Assert.Equal(read, key is not null);
		Assert.Equal(read, reason is null);
	}

	[Theory]
	[InlineData("frobnicate")]
	[InlineData("no-pty,frobnicate")]
	[InlineData("environment=\"A=b\"")]
	[InlineData("cert-authority")]
	[InlineData("principals=\"ada\"")]
	[InlineData("tunnel=\"0\"")]
	[InlineData("no-touch-required")]
	[InlineData("verify-required")]
	[InlineData("no-pty,no-pty")]
	[InlineData("no-pty,NO-PTY")]
	[InlineData("command=\"a\",command=\"a\"")]
	[InlineData("no-pty,")]
	[InlineData(",no-pty")]
	[InlineData("no-pty,,restrict")]
	[InlineData("no-pty=\"x\"")]
	[InlineData("command")]
	[InlineData("command=uptime")]
	[InlineData("command=\"\"")]
	[InlineData("command=\"a\"b")]
	[InlineData("command=\"a\u0001\"")]
	[InlineData("command=\"unterminated")]
	[InlineData("from=\"192.0.2.1\\\"")]
	[Trait("Case", "TC-AUTHKEYS-004")]
	public void OptionThatIsNotSupportedOrNotWellFormed_RejectsTheLine(string options)
	{
		Assert.Null(Parse($"{options} {_text}", out string? reason));
		Assert.NotNull(reason);
	}

	[Theory]
	[InlineData("command=\"echo a b\"", "echo a b")]
	[InlineData("command=\"say \\\"hi\\\", twice\"", "say \"hi\", twice")]
	[InlineData("command=\"a\\b\"", "a\\b")]
	[InlineData("COMMAND=\"x\"", "x")]
	[Trait("Case", "TC-AUTHKEYS-003")]
	public void QuotedValue_KeepsSpacesCommasAndQuotes(string options, string command)
	{
		SshAuthorizedKey? key = Parse($"{options} {_text}", out string? reason);

		Assert.Null(reason);
		Assert.Equal(new SshAuthorizedKeyOption("command-override", command, IsCritical: true), Assert.Single(key!.Options));
	}

	private static SshAuthorizedKey? Parse(string line, out string? reason) =>
		SshTextAuthorizedKeys.ParseLine(Encoding.UTF8.GetBytes(line), out reason);
}
