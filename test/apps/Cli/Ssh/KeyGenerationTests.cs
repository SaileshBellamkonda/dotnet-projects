// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

using GoldBull.Apps.Cli.Ssh.Doubles;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>Key generation and the rules of the command line that need no server.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class KeyGenerationTests : IDisposable
{
	private const string PASSPHRASE = "canary-passphrase-4471";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestFolder _folder = new();

	public KeyGenerationTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(60));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CLI-001")]
	public async Task Keygen_WritesAnEncryptedKeyAndAPublicKey_AndPrintsTheFingerprint()
	{
		Terminal terminal = new(PASSPHRASE, PASSPHRASE) { IsInteractive = true };

		int code = await terminal.RunAsync(Token, "keygen", "--out", _folder["key"]);

		Assert.Equal(0, code);
		string privateKey = await File.ReadAllTextAsync(_folder["key"], Token);
		Assert.StartsWith("-----BEGIN ENCRYPTED PRIVATE KEY-----", privateKey, StringComparison.Ordinal);
		byte[] blob = TestKeys.ReadPublicKeyFile(_folder["key.pub"]);
		using ECDsa opened = ECDsa.Create();
		opened.ImportFromEncryptedPem(privateKey, PASSPHRASE);
		Assert.Equal(TestKeys.Blob(opened), blob);
		Assert.Contains(TestKeys.Fingerprint(blob), terminal.Output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("rsa", 3072, "ssh-rsa")]
	[InlineData("ecdsa", 256, "ecdsa-sha2-nistp256")]
	[InlineData("ecdsa", 384, "ecdsa-sha2-nistp384")]
	[InlineData("ecdsa", 521, "ecdsa-sha2-nistp521")]
	[Trait("Case", "TC-CLI-002")]
	public async Task Keygen_MakesTheAskedType(string type, int bits, string keyType)
	{
		Terminal terminal = new(PASSPHRASE);

		int code = await terminal.RunAsync(Token, "keygen", "--out", _folder["key"], "--type", type, "--bits", $"{bits}");

		Assert.Equal(0, code);
		Assert.Equal(keyType, new PeerDataReader(TestKeys.ReadPublicKeyFile(_folder["key.pub"])).ReadText());
	}

	[Fact]
	[Trait("Case", "TC-CLI-002")]
	public async Task Keygen_RefusesRsaBelow2048Bits()
	{
		Terminal terminal = new(PASSPHRASE);

		int code = await terminal.RunAsync(Token, "keygen", "--out", _folder["key"], "--type", "rsa", "--bits", "1024");

		Assert.Equal(2, code);
		Assert.Empty(_folder.Files);
	}

	[Fact]
	[Trait("Case", "TC-CLI-003")]
	public async Task PrivateKeyFile_IsForItsOwnerOnly()
	{
		Terminal terminal = new(PASSPHRASE);

		Assert.Equal(0, await terminal.RunAsync(Token, "keygen", "--out", _folder["key"]));

		// The mode at the moment of creation cannot be seen from outside; the file must never be opened wider later.
		if (OperatingSystem.IsWindows())
		{
			AssertOwnerOnly(_folder["key"]);
		}
		else
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(_folder["key"]));
		}
	}

	[Fact]
	[Trait("Case", "TC-CLI-004")]
	public async Task Keygen_OverwritesOnlyWhenAsked()
	{
		await File.WriteAllTextAsync(_folder["key"], "something else", Token);

		int refused = await new Terminal(PASSPHRASE).RunAsync(Token, "keygen", "--out", _folder["key"]);
		string kept = await File.ReadAllTextAsync(_folder["key"], Token);
		int replaced = await new Terminal(PASSPHRASE).RunAsync(Token, "keygen", "--out", _folder["key"], "--overwrite");

		Assert.Equal((1, "something else"), (refused, kept));
		Assert.Equal(0, replaced);
		Assert.Contains("PRIVATE KEY", await File.ReadAllTextAsync(_folder["key"], Token), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("--passphrase", "keygen", "--out", "key")]
	[InlineData("--password", "sftp", "ls", "alice@127.0.0.1:1", "/", "--known-hosts", "known_hosts")]
	[Trait("Case", "TC-CLI-005")]
	public async Task SecretAsAnOption_IsAUsageError_AndIsNotEchoed(string option, params string[] command)
	{
		ArgumentNullException.ThrowIfNull(command);
		Terminal terminal = new();

		int code = await terminal.RunAsync(Token, [.. command, option, PASSPHRASE]);

		Assert.Equal(2, code);
		Assert.NotEmpty(terminal.Errors);
		Assert.DoesNotContain(PASSPHRASE, terminal.Output + terminal.Errors, StringComparison.Ordinal);
		Assert.Empty(_folder.Files);
	}

	[Fact]
	[Trait("Case", "TC-CLI-006")]
	public async Task EmptyPassphrase_NeedsTheUnencryptedOption_WhichWarns()
	{
		Terminal refused = new(string.Empty);
		Terminal allowed = new(string.Empty);

		int without = await refused.RunAsync(Token, "keygen", "--out", _folder["key"]);
		int written = _folder.Files.Count();
		int with = await allowed.RunAsync(Token, "keygen", "--out", _folder["key"], "--unencrypted");

		Assert.Equal((2, 0), (without, written));
		Assert.Equal(0, with);
		Assert.StartsWith("-----BEGIN PRIVATE KEY-----", await File.ReadAllTextAsync(_folder["key"], Token), StringComparison.Ordinal);
		Assert.Contains("warning", allowed.Errors, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[Trait("Case", "TC-CLI-007")]
	public async Task PassphrasesThatDiffer_WriteNothing_AndShowNothing()
	{
		Terminal terminal = new(PASSPHRASE, "canary-other-9921") { IsInteractive = true };

		int code = await terminal.RunAsync(Token, "keygen", "--out", _folder["key"]);

		Assert.Equal(2, code);
		Assert.Equal(2, terminal.Prompts.Count);
		Assert.Empty(_folder.Files);
		Assert.DoesNotContain("canary", terminal.Output + terminal.Errors, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData()]
	[InlineData("frobnicate")]
	[InlineData("keygen")]
	[Trait("Case", "TC-CLI-008")]
	public async Task UsageErrors_PrintTheUsageOnStandardError(params string[] arguments)
	{
		Terminal terminal = new();

		int code = await terminal.RunAsync(Token, arguments);

		Assert.Equal(2, code);
		Assert.Contains("keygen", terminal.Errors, StringComparison.Ordinal);
		Assert.Empty(terminal.Output);
	}

	public void Dispose()
	{
		_folder.Dispose();
		_timeout.Dispose();
	}

	[SupportedOSPlatform("windows")]
	private static void AssertOwnerOnly(string path)
	{
		using WindowsIdentity current = WindowsIdentity.GetCurrent();

		AuthorizationRuleCollection rules = new FileInfo(path).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier));

		Assert.All(rules.Cast<FileSystemAccessRule>(), rule => Assert.Equal(current.User, rule.IdentityReference));
		Assert.NotEmpty(rules);
	}
}
