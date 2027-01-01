// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Accounts.Root;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Sftp.Client;
using GoldBull.Ssh.Sftp.Models;
using GoldBull.Ssh.Sftp.Server.Middleware;

namespace GoldBull.Ssh.Server.Accounts.Middleware;

/// <summary>SFTP middleware of a server with operating system accounts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class SftpAccountMiddlewareTests
{
	private const string HOME = KeyHomes.HOMES + "/goldbull-pam";

	/// <summary>TC-MWSFTP-009: the middleware of the server process is asked, once for each judgement, and can refuse.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-MWSFTP-009")]
	public async Task SftpMiddleware_WithAccounts_RunsInTheServerProcess()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		string folder = $"{HOME}/middleware-{Guid.NewGuid():N}";
		Directory.CreateDirectory(folder);
		await File.WriteAllTextAsync($"{folder}/file", "kept", token);
		await OwnAsync(folder, TestContext.Current.CancellationToken);
		Recorder policy = new();
		Probe probe = new();
		await using LoginServer server = await SftpSessions.StartAsync(policy, builder => builder.AddMiddleware("test", "sftp", probe));
		await using ISshSftpClient client = await SftpSessions.OpenAsync(server);

		await foreach (SshSftpEntry _ in client.ReadDirectoryAsync(folder, token))
		{
		}

		await client.RenameAsync($"{folder}/file", $"{folder}/moved", cancellationToken: token);

		Assert.NotEmpty(policy.Asked);
		Assert.Equal(policy.Asked, probe.Asked);
		Assert.All(probe.Users, static user => Assert.Equal(PamSessions.USER, user.UserName));
		Assert.Equal(policy.Users, probe.Users);

		probe.Refuses = true;

		Assert.Equal(
			SshSftpStatusCode.PermissionDenied,
			await SftpSessions.StatusAsync(async () => await client.RenameAsync($"{folder}/moved", $"{folder}/again", cancellationToken: token)));
		Assert.Equal("kept", await File.ReadAllTextAsync($"{folder}/moved", token));
		Assert.False(File.Exists($"{folder}/again"));
		SshAuditEvent denied = Assert.Single(server.Trail(), static one => one.Type == SshAuditEventTypes.POLICY_DECISION && one.Outcome == SshAuditOutcome.Denied);
		Assert.Equal("test/sftp", denied.Properties!["middleware"]);
		Assert.DoesNotContain(server.Trail(), static one => one.Type == SshAuditEventTypes.FILE_OPERATION && one.Target!.EndsWith("/again", StringComparison.Ordinal));
	}

	private static async Task OwnAsync(string path, CancellationToken cancellationToken = default)
	{
		using System.Diagnostics.Process process = System.Diagnostics.Process.Start("/bin/chown", ["-R", "-h", $"{PamSessions.USER}:", path]);
		await process.WaitForExitAsync(cancellationToken);
		Assert.Equal(0, process.ExitCode);
	}

	private sealed class Recorder : ISshPathPolicy
	{
		private readonly ConcurrentQueue<string> _asked = new();

		private readonly ConcurrentQueue<SshAuthenticatedUser> _users = new();

		public IReadOnlyList<string> Asked => [.. _asked];

		public IReadOnlyList<SshAuthenticatedUser> Users => [.. _users];

		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default)
		{
			_users.Enqueue(request.User);
			_asked.Enqueue($"{request.Operation} {request.Path}");

			return ValueTask.FromResult(SshAuthorizationDecision.Allow);
		}
	}

	private sealed class Probe : ISshServerMiddleware<SshSftpMiddlewareContext>
	{
		private readonly ConcurrentQueue<string> _asked = new();

		public IReadOnlyList<string> Asked => [.. _asked];

		private readonly ConcurrentQueue<SshAuthenticatedUser> _users = new();

		public IReadOnlyList<SshAuthenticatedUser> Users => [.. _users];

		public bool Refuses { get; set; }

		public ValueTask InvokeAsync(SshSftpMiddlewareContext context, SshMiddlewareNext<SshSftpMiddlewareContext> next, CancellationToken cancellationToken = default)
		{
			_asked.Enqueue($"{context.Operation} {context.Path}");
			_users.Enqueue(context.User);

			return Refuses ? ValueTask.CompletedTask : next(context, cancellationToken);
		}
	}
}
