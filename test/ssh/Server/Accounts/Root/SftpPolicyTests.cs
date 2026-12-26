// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Sftp.Client;
using GoldBull.Ssh.Sftp.FileSystem;
using GoldBull.Ssh.Sftp.Models;
using GoldBull.Ssh.Sftp.Server;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>
/// The rules of the server hold in the monitor. The network process of these tests has no path policy, no quota and
/// records nothing, so whatever is refused or recorded is the monitor's doing.
/// </summary>
/// <remarks>Specification: draft-ietf-secsh-filexfer-13 section 8.8; otherwise GoldBull design.</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class SftpPolicyTests
{
	private const string HOME = KeyHomes.HOMES + "/goldbull-pam";

	/// <summary>TC-ACCOUNTS-119: a denied path stays denied by every way to it, and the monitor records it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-119")]
	public async Task SftpPolicy_DeniedPath_IsDeniedByEveryWay()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		string folder = $"{HOME}/policy-{Guid.NewGuid():N}";
		Directory.CreateDirectory($"{folder}/denied");
		await File.WriteAllTextAsync($"{folder}/denied/file", "kept", token);
		File.CreateSymbolicLink($"{folder}/way", $"{folder}/denied/file");
		await File.WriteAllTextAsync($"{folder}/free", "free", token);
		await OwnAsync(folder);
		await using LoginServer server = await SftpSessions.StartAsync();
		await using ISshSftpClient client = await SftpSessions.OpenAsync(server);

		Func<Task>[] attempts =
		[
			() => SftpSessions.ReadAsync(client, $"{folder}/denied/file"),
			() => SftpSessions.ReadAsync(client, $"{folder}/way"),
			() => SftpSessions.WriteAsync(client, $"{folder}/denied/new", "x"),
			async () => _ = await client.GetAttributesAsync($"{folder}/way", followFinalLink: true, token),
			async () => await client.RemoveFileAsync($"{folder}/denied/file", token),
			async () => await client.RenameAsync($"{folder}/free", $"{folder}/denied/free", cancellationToken: token),
			async () => await client.RenameAsync($"{folder}/denied/file", $"{folder}/out", cancellationToken: token),
			async () => await client.CreateHardLinkAsync($"{folder}/out", $"{folder}/denied/file", token),
			async () => await client.CopyFileAsync($"{folder}/way", $"{folder}/out", cancellationToken: token),
			async () => await client.SetAttributesAsync($"{folder}/way", new SshSftpAttributes { Permissions = 0x1FF }, token),
			async () => await client.CreateDirectoryAsync($"{folder}/free/../denied/sub", new SshSftpAttributes(), token),
		];

		foreach (Func<Task> attempt in attempts)
		{
			Assert.Equal(SshSftpStatusCode.PermissionDenied, await SftpSessions.StatusAsync(attempt));
		}

		Assert.Equal("kept", await File.ReadAllTextAsync($"{folder}/denied/file", token));
		Assert.False(File.Exists($"{folder}/out"));
		Assert.Contains(server.Trail(), static one => one.Type == SshAuditEventTypes.POLICY_DECISION && one.Outcome == SshAuditOutcome.Denied);
		await SftpSessions.WriteAsync(client, $"{folder}/free", "changed");
		Assert.Contains(
			server.Trail(),
			one => one.Type == SshAuditEventTypes.FILE_OPERATION && one.Target == $"{folder}/free" && one.Action == "open-write");
	}

	/// <summary>TC-ACCOUNTS-120: a use that is held is asked of the approver of the server, once for the use.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-120")]
	public async Task SftpPolicy_HeldUse_NeedsTheApprover()
	{
		KeyHomes.SkipUnlessContainer();
		Refusing approver = new();
		await using LoginServer server = await SftpSessions.StartAsync(more: builder => builder.UseApprover("test", approver));
		await using ISshSftpClient client = await SftpSessions.OpenAsync(server);

		Assert.Equal(
			SshSftpStatusCode.PermissionDenied,
			await SftpSessions.StatusAsync(() => SftpSessions.WriteAsync(client, $"{HOME}/asked-{Guid.NewGuid():N}", "x")));
		Assert.Single(approver.Asked);
	}

	/// <summary>TC-ACCOUNTS-121: the quota of the server is counted in the monitor.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-121")]
	public async Task SftpPolicy_Quota_HoldsInTheMonitor()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		string path = $"{HOME}/quota-{Guid.NewGuid():N}";
		Ledger ledger = new();
		await using LoginServer server = await SftpSessions.StartAsync(
			more: builder => builder.ConfigureChannels(channels => channels.UseSftpQuotaLedger("test", ledger)),
			configure: static options => options.MaximumBytesPerUser = 4);
		await using ISshSftpClient client = await SftpSessions.OpenAsync(server);

		Assert.Equal(SshSftpStatusCode.QuotaExceeded, await SftpSessions.StatusAsync(() => SftpSessions.WriteAsync(client, path, "too long")));
		await SftpSessions.WriteAsync(client, path, "four");
		File.Delete(path);
		Assert.NotEmpty(ledger.Users);
	}

	/// <summary>TC-ACCOUNTS-138: a copy the quota has no room for leaves what was at its target.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-138")]
	public async Task SftpPolicy_CopyOverQuota_KeepsTheTarget()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		string source = $"{HOME}/copy-{Guid.NewGuid():N}";
		string target = $"{HOME}/copy-{Guid.NewGuid():N}";
		Ledger ledger = new();
		await using LoginServer server = await SftpSessions.StartAsync(
			more: builder => builder.ConfigureChannels(channels => channels.UseSftpQuotaLedger("test", ledger)),
			configure: static options => options.MaximumBytesPerUser = 900_000);
		await using ISshSftpClient client = await SftpSessions.OpenAsync(server);
		await SftpSessions.WriteAsync(client, source, new string('a', 600_000));
		await SftpSessions.WriteAsync(client, target, "zz");

		Assert.Equal(SshSftpStatusCode.QuotaExceeded, await SftpSessions.StatusAsync(async () => await client.CopyFileAsync(source, target, overwrite: true, token)));
		Assert.Equal("zz", await SftpSessions.ReadAsync(client, target));
		File.Delete(source);
		File.Delete(target);
	}

	/// <summary>TC-ACCOUNTS-122: a quota the built-in ledger would count stops the start.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-122")]
	public async Task SftpPolicy_BuiltInQuota_DoesNotStart()
	{
		KeyHomes.SkipUnlessContainer();

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(
			() => SftpSessions.StartAsync(configure: static options => options.MaximumBytesPerUser = 4));

		Assert.Contains("quota ledger", refused.Message, StringComparison.Ordinal);
	}

	/// <summary>TC-ACCOUNTS-123: a lock of one connection holds against another, and ends with its handle.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-123")]
	public async Task SftpPolicy_Lock_SpansConnections()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		string path = $"{HOME}/lock-{Guid.NewGuid():N}";
		SshSftpOpenRequest opening = new()
		{
			Access = SshSftpAccessModes.Read | SshSftpAccessModes.Write,
			Disposition = SshSftpOpenDisposition.OpenOrCreate,
		};
		await using LoginServer server = await SftpSessions.StartAsync();
		await using ISshSftpClient first = await SftpSessions.OpenAsync(server);
		await using ISshSftpClient second = await SftpSessions.OpenAsync(server);
		ISshSftpFile held = await first.OpenFileAsync(path, opening, token);
		await using ISshSftpFile other = await second.OpenFileAsync(path, opening, token);
		await held.LockAsync(0, 10, SshSftpLockModes.Write | SshSftpLockModes.Advisory, token);

		Assert.Equal(
			SshSftpStatusCode.ByteRangeLockRefused,
			await SftpSessions.StatusAsync(async () => await other.LockAsync(5, 10, SshSftpLockModes.Write | SshSftpLockModes.Advisory, token)));

		await held.DisposeAsync();
		await other.LockAsync(5, 10, SshSftpLockModes.Write | SshSftpLockModes.Advisory, token);
		File.Delete(path);
	}

	/// <summary>TC-ACCOUNTS-130: the home folder is told only where the rules of the server let it be looked at.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-130")]
	public async Task SftpPolicy_HomeDirectory_IsJudgedByTheMonitor()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		await using LoginServer server = await SftpSessions.StartAsync(new Hidden(HOME));
		await using ISshSftpClient client = await SftpSessions.OpenAsync(server);

		SshSftpStatusCode status = await SftpSessions.StatusAsync(async () => _ = await client.GetHomeDirectoryAsync(PamSessions.USER, token));

		Assert.Equal(SshSftpStatusCode.PermissionDenied, status);
		Assert.Contains(
			server.Trail(),
			static one => one.Type == SshAuditEventTypes.POLICY_DECISION && one.Outcome == SshAuditOutcome.Denied && one.Target == HOME);
	}

	private static async Task OwnAsync(string folder)
	{
		using System.Diagnostics.Process process = System.Diagnostics.Process.Start("/bin/chown", ["-R", "-h", $"{PamSessions.USER}:", folder]);
		await process.WaitForExitAsync(TestContext.Current.CancellationToken);
		Assert.Equal(0, process.ExitCode);
	}

	private sealed class Hidden(string path) : ISshPathPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.Path == path ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow);
	}

	private sealed class Refusing : ISshApprover
	{
		public ConcurrentQueue<SshApprovalRequest> Asked { get; } = new();

		public ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default)
		{
			Asked.Enqueue(request);

			return ValueTask.FromResult(new SshApproval { Approved = false });
		}
	}

	private sealed class Ledger : ISshSftpQuotaLedger
	{
		private long _bytes;

		public ConcurrentQueue<string> Users { get; } = new();

		public ValueTask<bool> TryChangeAsync(
			string userName,
			ISshSftpFileSystem files,
			SshSftpUsage change,
			SshSftpUsage limit,
			CancellationToken cancellationToken = default)
		{
			Users.Enqueue(userName);

			if (change.Bytes > 0 && _bytes + change.Bytes > limit.Bytes)
			{
				return ValueTask.FromResult(false);
			}

			_bytes += change.Bytes;

			return ValueTask.FromResult(true);
		}

		public ValueTask<SshSftpUsage> GetUsageAsync(string userName, ISshSftpFileSystem files, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshSftpUsage(_bytes, 0));
	}
}
