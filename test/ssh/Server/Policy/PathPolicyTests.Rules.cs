// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy.Doubles;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>The path rules asked directly, and through a file transfer for moving what a rule restricts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public sealed partial class PathPolicyTests
{
	private const SshPathOperation READ = SshPathOperation.Read;
	private const SshPathOperation DELETE = SshPathOperation.Delete;

	// A file service of a consumer may pass a path it did not normalize; the policy then refuses it.
	[Theory]
	[InlineData("")]
	[InlineData("srv/data/file")]
	[InlineData("/srv/data/../etc/passwd")]
	[InlineData("/srv/data/./file")]
	[InlineData("/srv//data/file")]
	[InlineData("//srv/data/file")]
	[InlineData("/srv/data/..")]
	[InlineData("/srv/data/file\0.txt")]
	[Trait("Case", "TC-POLICY-014")]
	public async Task PathThatIsNotNormalized_IsDenied(string path) =>
		Assert.Equal(SshAuthorizationDecision.Deny, await AskAsync(Paths(Rule("/", SshAccessRuleEffect.Allow)), path, READ));

	[Fact]
	[Trait("Case", "TC-POLICY-014")]
	public async Task Folder_IsMatchedByWholeNamesAndADenialUnderItWins()
	{
		SshAccessPolicy policy = Paths(
			Rule("/srv/data/", SshAccessRuleEffect.Allow),
			Rule("/srv/data/secret", SshAccessRuleEffect.Deny),
			Rule("/srv/data/held", SshAccessRuleEffect.RequireApproval));

		Assert.Equal(SshAuthorizationDecision.Allow, await AskAsync(policy, "/srv/data", READ));
		Assert.Equal(SshAuthorizationDecision.Allow, await AskAsync(policy, "/srv/data/secrets", READ));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(policy, "/srv", READ));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(policy, "/srv/database", READ));
		Assert.Equal(SshAuthorizationDecision.Deny, await AskAsync(policy, "/srv/data/secret", READ));
		Assert.Equal(SshAuthorizationDecision.Deny, await AskAsync(policy, "/srv/data/secret/key", READ));
		Assert.Equal(SshAuthorizationDecision.RequireApproval, await AskAsync(policy, "/srv/data/held/key", READ));
	}

	// A rename asks about deleting what is moved. What a rule restricts would be out of its reach afterwards.
	[Theory]
	[InlineData("/srv/secret/key", SshAuthorizationDecision.Deny)]
	[InlineData("/srv/secret", SshAuthorizationDecision.Deny)]
	[InlineData("/srv", SshAuthorizationDecision.Deny)]
	[InlineData("/", SshAuthorizationDecision.Deny)]
	[InlineData("/srv/held", SshAuthorizationDecision.Deny)]
	[InlineData("/srv/other", SshAuthorizationDecision.Allow)]
	[InlineData("/srv/secrets", SshAuthorizationDecision.Allow)]
	[Trait("Case", "TC-POLICY-014")]
	public async Task RestrictedContent_CannotBeMovedAway(string path, SshAuthorizationDecision expected)
	{
		SshPathAccessRule unreadable = Rule("/srv/secret", SshAccessRuleEffect.Deny);
		unreadable.Operations.Add(READ);
		SshPathAccessRule held = Rule("/srv/held/inner", SshAccessRuleEffect.RequireApproval);
		held.Operations.Add(READ);
		SshAccessPolicy policy = Paths(Rule("/", SshAccessRuleEffect.Allow), unreadable, held);

		SshAuthorizationDecision decision = await AskAsync(policy, path, DELETE);

		Assert.Equal(expected, path == "/srv/held" ? Refused(decision) : decision);

		static SshAuthorizationDecision Refused(SshAuthorizationDecision decision) =>
			decision == SshAuthorizationDecision.RequireApproval ? SshAuthorizationDecision.Deny : decision;
	}

	// A file system that ignores case can be served from any platform, so a restriction holds however a name is cased.
	[Theory]
	[InlineData("/srv/SECRET/key", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/SRV/Secret", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/Srv/HELD/key", READ, SshAuthorizationDecision.RequireApproval)]
	[InlineData("/SRV", DELETE, SshAuthorizationDecision.Deny)]
	[InlineData("/SRV/Held", DELETE, SshAuthorizationDecision.RequireApproval)]
	[InlineData("/srv/Other", READ, SshAuthorizationDecision.Allow)]
	[Trait("Case", "TC-POLICY-016")]
	public async Task DeniedOrHeldFolder_IsMatchedInAnyCase(string path, SshPathOperation operation, SshAuthorizationDecision expected)
	{
		SshAccessPolicy policy = Paths(
			Rule("/", SshAccessRuleEffect.Allow),
			Rule("/srv/secret", SshAccessRuleEffect.Deny),
			Rule("/srv/held/inner", SshAccessRuleEffect.RequireApproval),
			Rule("/srv/held", SshAccessRuleEffect.RequireApproval));

		// The delete of /SRV also moves the held folders, and the denial wins.
		Assert.Equal(expected, await AskAsync(policy, path, operation));
	}

	// A grant follows the platform: without case on Windows, and elsewhere only as written.
	[Theory]
	[InlineData("/SRV/data/file")]
	[InlineData("/srv/Data/file")]
	[InlineData("/srv/DATA")]
	[Trait("Case", "TC-POLICY-016")]
	public async Task AllowedFolder_IsMatchedAsThePlatformComparesNames(string path) =>
		Assert.Equal(
			OperatingSystem.IsWindows() ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain,
			await AskAsync(Paths(Rule("/srv/data", SshAccessRuleEffect.Allow)), path, READ));

	// FAT and SMB shares, mounted anywhere, read a name without its trailing dots and spaces.
	[Theory]
	[InlineData("/srv/secret./key", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/srv/secret /key", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/srv./SECRET. . /key", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/srv/odd", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/srv/held./key", READ, SshAuthorizationDecision.RequireApproval)]
	[InlineData("/srv.", DELETE, SshAuthorizationDecision.Deny)]
	[InlineData("/srv/secret.d/key", READ, SshAuthorizationDecision.Allow)]
	[InlineData("/srv/.secret/key", READ, SshAuthorizationDecision.Allow)]
	// A name of dots and spaces alone stays as it is: it is neither nothing nor "..".
	[InlineData("/srv/.../secret", READ, SshAuthorizationDecision.Allow)]
	[InlineData("/srv/.. ", READ, SshAuthorizationDecision.Allow)]
	[Trait("Case", "TC-POLICY-016")]
	public async Task DeniedOrHeldFolder_IsMatchedWithoutTrailingDotsAndSpaces(string path, SshPathOperation operation, SshAuthorizationDecision expected)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows paths with such names are refused outright.");
		SshAccessPolicy policy = Paths(
			Rule("/", SshAccessRuleEffect.Allow),
			Rule("/srv/secret", SshAccessRuleEffect.Deny),
			Rule("/srv/odd. ", SshAccessRuleEffect.Deny),
			Rule("/srv/held", SshAccessRuleEffect.RequireApproval));

		Assert.Equal(expected, await AskAsync(policy, path, operation));
	}

	// An 8.3 short name that nothing resolved may stand for any name, so a restriction takes it for its own.
	[Theory]
	[InlineData("/srv/SECRET~1/key", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/SRV~1/se1a2b~1/key", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/srv/SECRET~1./key", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/srv/MYDATA~2.OLD/key", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/SRV~1", DELETE, SshAuthorizationDecision.Deny)]
	[InlineData("/srv/HELD~1/key", READ, SshAuthorizationDecision.Deny)]
	[InlineData("/srv/secret~/key", READ, SshAuthorizationDecision.Allow)]
	[InlineData("/srv/~1/key", READ, SshAuthorizationDecision.Allow)]
	[InlineData("/srv/secret~x/key", READ, SshAuthorizationDecision.Allow)]
	[InlineData("/srv/longername~1/key", READ, SshAuthorizationDecision.Allow)]
	[InlineData("/srv/se cr~1/key", READ, SshAuthorizationDecision.Allow)]
	[InlineData("/srv/secret~1.backup/key", READ, SshAuthorizationDecision.Allow)]
	[Trait("Case", "TC-POLICY-016")]
	public async Task DeniedFolder_IsMatchedByAnUnresolvedShortName(string path, SshPathOperation operation, SshAuthorizationDecision expected)
	{
		SshAccessPolicy policy = Paths(
			Rule("/", SshAccessRuleEffect.Allow),
			Rule("/srv/secret", SshAccessRuleEffect.Deny),
			Rule("/srv/my data.old", SshAccessRuleEffect.Deny));

		Assert.Equal(expected, await AskAsync(policy, path, operation));
	}

	[Theory]
	[InlineData("/srv/data./file")]
	[InlineData("/srv/data /file")]
	[Trait("Case", "TC-POLICY-016")]
	public async Task AllowedFolder_DoesNotCoverANameWithTrailingDotsOrSpaces(string path) =>
		Assert.Equal(
			OperatingSystem.IsWindows() ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Abstain,
			await AskAsync(Paths(Rule("/srv/data", SshAccessRuleEffect.Allow)), path, READ));

	[Theory]
	[InlineData("/open./file")]
	[InlineData("/open /file")]
	[InlineData("/open/file::$DATA")]
	[InlineData("/open\\file")]
	[Trait("Case", "TC-POLICY-016")]
	public async Task NameThatWindowsReadsAsAnother_IsDeniedOnWindows(string path)
	{
		SshAccessPolicy policy = Paths(Rule("/", SshAccessRuleEffect.Allow));

		SshAuthorizationDecision decision = await AskAsync(policy, path, READ);

		Assert.Equal(OperatingSystem.IsWindows() ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow, decision);
	}

	[Theory]
	[InlineData("")]
	[InlineData("srv")]
	[InlineData("/srv/../etc")]
	[InlineData("/srv//data")]
	[Trait("Case", "TC-POLICY-014")]
	public void FolderThatIsNotAbsoluteAndNormalized_IsRefused(string folder) =>
		Assert.Throws<ArgumentException>(() => Paths(Rule(folder, SshAccessRuleEffect.Deny)));

	[Fact]
	[Trait("Case", "TC-POLICY-015")]
	public async Task RenamingAFolderAboveARestrictedOne_IsDeniedOverSftp()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules
			.Sessions()
			.Session(SshSessionAccessKind.Subsystem, "sftp")
			.Path("/")
			.Path("/srv/secret", SshAccessRuleEffect.Deny, SshPathOperation.Read));
		Write(server.Root, "srv/secret", "key", "hidden");
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		await using ISshSftpClient sftp = await peer.SftpAsync(Token);

		foreach ((string from, string to) in new[] { ("/srv", "/moved"), ("/srv/secret", "/moved"), ("/srv/secret/key", "/key") })
		{
			SshSftpException denied = await Assert.ThrowsAsync<SshSftpException>(async () => await sftp.RenameAsync(from, to, cancellationToken: Token));
			Assert.Equal(SshSftpStatusCode.PermissionDenied, denied.Status);
		}

		await AssertDeniedAsync(sftp, "/srv/secret/key");
		Assert.True(File.Exists(Path.Combine(server.Root, "srv", "secret", "key")));
	}

	private static SshPathAccessRule Rule(string folder, SshAccessRuleEffect effect) => new() { Folder = folder, Effect = effect };

	private static SshAccessPolicy Paths(params SshPathAccessRule[] rules)
	{
		SshAccessPolicyOptions options = new();

		foreach (SshPathAccessRule rule in rules)
		{
			options.Paths.Add(rule);
		}

		return new SshAccessPolicy(options);
	}

	private ValueTask<SshAuthorizationDecision> AskAsync(SshAccessPolicy policy, string path, SshPathOperation operation) =>
		policy.AuthorizeAsync(
			new SshPathRequest
			{
				User = new SshAuthenticatedUser { UserName = PolicyServer.USER, Methods = ["publickey"] },
				Connection = new NamedConnection(PolicyServer.USER),
				Path = path,
				Operation = operation,
			},
			Token);
}
