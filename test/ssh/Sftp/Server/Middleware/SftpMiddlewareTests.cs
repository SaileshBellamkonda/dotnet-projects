// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Middleware;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpMiddlewareTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Trail _trail = new();

	public SftpMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWSFTP-001")]
	public async Task EachPathJudgement_CallsTheMiddlewareOnce_WithItsOperationAndPath()
	{
		RecordingPathPolicy policy = new();
		SftpProbe probe = new();
		await using SftpHost host = await StartAsync(probe, policy, cancellationToken: Token);
		await File.WriteAllTextAsync(host.Local("file"), "content", Token);
		SftpClient client = await host.OpenAsync(Token, version: 6);

		byte[] handle = await client.CreateAsync("new", Token);
		_ = await client.HandleAsync(CLOSE, handle, Token);
		_ = await client.StatAsync("file", Token);
		_ = await client.RequestAsync(MKDIR, Token, static fields => fields.WriteString("folder").WriteUInt32(0).WriteByte(2));
		SftpReply listed = await client.PathAsync(OPENDIR, "folder", Token);
		_ = await client.HandleAsync(CLOSE, listed.Handle, Token);
		_ = await client.RequestAsync(RENAME, Token, static fields => fields.WriteString("file").WriteString("moved").WriteUInt32(0));
		_ = await client.PathAsync(REMOVE, "moved", Token);
		_ = await client.ExtendedAsync("space-available", Token, static fields => fields.WriteString("folder"));

		Assert.NotEmpty(policy.Asked);
		Assert.Equal(policy.Asked, probe.Seen.Select(static context => $"{context.Operation} {context.Path}"));
		Assert.Equal(policy.Users, probe.Seen.Select(static context => context.User));
	}

	[Fact]
	[Trait("Case", "TC-MWSFTP-002")]
	public async Task AfterTheApproval_AndBeforeTheRecords()
	{
		RecordingPathPolicy policy = new() { Otherwise = SshAuthorizationDecision.RequireApproval };
		SftpProbe probe = new();
		List<(int Approvals, int Recorded)> at = [];
		// An approval is recorded as a decision of its own action, which comes before.
		probe.Sees = _ => at.Add((_trail.Approvals, _trail.Events.Count(static item =>
			item.Action != "approval" && item.Type is SshAuditEventTypes.POLICY_DECISION or SshAuditEventTypes.FILE_OPERATION)));
		await using SftpHost host = await StartAsync(probe, policy, cancellationToken: Token);
		SftpClient client = await host.OpenAsync(Token);

		_trail.Clear();

		_ = await client.CreateAsync("new", Token);

		Assert.NotEmpty(at);
		Assert.Equal((1, 0), at[0]);
		await UntilAsync(() => _trail.Events.Any(static item => item.Type == SshAuditEventTypes.FILE_OPERATION), TestContext.Current.CancellationToken);
		Assert.Contains(_trail.Events, static item => item.Type == SshAuditEventTypes.POLICY_DECISION && item.Action != "approval");
	}

	[Theory]
	[InlineData(false, REMOVE)]
	[InlineData(true, REMOVE)]
	[InlineData(false, RENAME)]
	[InlineData(true, RENAME)]
	[InlineData(false, MKDIR)]
	[InlineData(true, MKDIR)]
	[InlineData(false, OPEN)]
	[InlineData(true, OPEN)]
	[Trait("Case", "TC-MWSFTP-003")]
	public async Task ARefusedOperation_ChangesNothing_AndIsRecordedAsDenied(bool throws, byte request)
	{
		SftpProbe probe = new() { Refuses = true, Throws = throws };
		await using SftpHost host = await StartAsync(probe, cancellationToken: Token);
		await File.WriteAllTextAsync(host.Local("file"), "content", Token);
		SftpClient client = await host.OpenAsync(Token);

		uint status = request switch
		{
			REMOVE => (await client.PathAsync(REMOVE, "file", Token)).Status,
			RENAME => (await client.RequestAsync(RENAME, Token, static fields => fields.WriteString("file").WriteString("moved"))).Status,
			MKDIR => (await client.RequestAsync(MKDIR, Token, static fields => fields.WriteString("folder").WriteUInt32(0))).Status,
			_ => (await client.OpenFileAsync("file", FXF_WRITE | FXF_TRUNC | FXF_CREAT, Token)).Status,
		};

		Assert.Equal(PERMISSION_DENIED, status);
		Assert.Equal("content", await File.ReadAllTextAsync(host.Local("file"), Token));
		Assert.Single(Directory.GetFileSystemEntries(host.Root));
		await UntilAsync(() => _trail.Events.Any(static item => item.Outcome == SshAuditOutcome.Denied), TestContext.Current.CancellationToken);
		SshAuditEvent denied = Assert.Single(_trail.Events, static item => item.Outcome == SshAuditOutcome.Denied);
		SshSftpMiddlewareContext asked = Assert.Single(probe.Seen);
		Assert.Equal(SshAuditEventTypes.POLICY_DECISION, denied.Type);
		Assert.Equal(asked.Operation.ToString(), denied.Action);
		Assert.Equal(asked.Path, denied.Target);
		Assert.Equal("tests/sftp", denied.Properties!["middleware"]);
		Assert.DoesNotContain(_trail.Events, static item => item.Type == SshAuditEventTypes.FILE_OPERATION);
		Assert.DoesNotContain(_trail.Events, static item => item.Type == SshAuditEventTypes.POLICY_DECISION && item.Outcome == SshAuditOutcome.Success);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWSFTP-004")]
	public async Task AfterARefusalOfThePolicies_TheMiddlewareIsNotCalled(bool approvalDeclined)
	{
		RecordingPathPolicy policy = approvalDeclined
			? new() { Otherwise = SshAuthorizationDecision.RequireApproval }
			: new() { Denies = static _ => true };
		_trail.Approves = false;
		SftpProbe probe = new();
		await using SftpHost host = await StartAsync(probe, policy, cancellationToken: Token);
		await File.WriteAllTextAsync(host.Local("file"), "content", Token);
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(REMOVE, "file", Token)).Status);

		Assert.Empty(probe.Seen);
		Assert.True(File.Exists(host.Local("file")));
	}

	[Fact]
	[Trait("Case", "TC-MWSFTP-005")]
	public async Task ReadsAndWritesOnAnOpenFile_CallNothing()
	{
		SftpProbe probe = new();
		await using SftpHost host = await StartAsync(probe, cancellationToken: Token);
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = (await client.OpenFileAsync("file", FXF_READ | FXF_WRITE | FXF_CREAT, Token)).Handle;
		int before = probe.Seen.Count;

		for (ulong offset = 0; offset < 40; offset += 4)
		{
			Assert.Equal(OK, await client.WriteAsync(handle, offset, "data"u8.ToArray(), Token));
			_ = await client.ReadAsync(handle, offset, 4, Token);
		}

		Assert.NotEqual(0, before);
		Assert.Equal(before, probe.Seen.Count);
	}

	[Fact]
	[Trait("Case", "TC-MWSFTP-006")]
	public async Task AMiddlewareThatHangs_IsRefusedAtTheTimeLimit()
	{
		ManualTimeProvider time = new();
		SftpProbe probe = new() { Hangs = true };
		await using SftpHost host = await StartAsync(probe, time: time, cancellationToken: Token);
		await File.WriteAllTextAsync(host.Local("file"), "content", Token);
		SftpClient client = await host.OpenAsync(Token);

		Task<SftpReply> removed = client.PathAsync(REMOVE, "file", Token);
		await probe.Entered.Task.WaitAsync(Token);
		time.Advance(TimeSpan.FromSeconds(31));

		Assert.Equal(PERMISSION_DENIED, (await removed).Status);
		Assert.True(File.Exists(host.Local("file")));
		await UntilAsync(() => _trail.Events.Any(static item => item.Outcome == SshAuditOutcome.Denied), TestContext.Current.CancellationToken);
		Assert.Equal("tests/sftp", Assert.Single(_trail.Events, static item => item.Outcome == SshAuditOutcome.Denied).Properties!["middleware"]);
	}

	[Fact]
	[Trait("Case", "TC-MWSFTP-007")]
	public async Task TheBuilderOrders_ABaseContextAndTheSftpContext()
	{
		List<string> ran = [];
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Server = builder => _ = builder
				.AddMiddleware(SftpHost.OWNER, "sftp", new Named<SshSftpMiddlewareContext>("sftp", ran))
				.AddMiddleware(SftpHost.OWNER, "command", new Named<SshCommandMiddlewareContext>("command", ran))
				.AddMiddleware(SftpHost.OWNER, "base", new Named<SshServerContext>("base", ran))
				.UseMiddleware(static pipeline => pipeline.For<SshSftpMiddlewareContext>(static block => _ = block.Use("tests/base").Use("tests/sftp"))),
		});
		await File.WriteAllTextAsync(host.Local("file"), "content", Token);
		SftpClient client = await host.OpenAsync(Token);
		ran.Clear();

		Assert.Equal(OK, (await client.PathAsync(REMOVE, "file", Token)).Status);

		Assert.Equal(["base", "sftp"], ran);
	}

	[Fact]
	[Trait("Case", "TC-MWSFTP-008")]
	public async Task AnItemSetAtTheLogin_IsSeenByTheSftpMiddleware()
	{
		SftpProbe probe = new();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Server = builder => _ = builder
				.AddMiddleware(SftpHost.OWNER, "login", new Marking())
				.AddMiddleware(SftpHost.OWNER, "sftp", probe),
		});
		await File.WriteAllTextAsync(host.Local("file"), "content", Token);
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(OK, (await client.PathAsync(REMOVE, "file", Token)).Status);

		SshSftpMiddlewareContext context = Assert.Single(probe.Seen);
		Assert.True(context.Items.TryGetValue(typeof(Marking), out object? mark));
		Assert.Equal(SftpHost.USER, mark);
	}

	private static async Task UntilAsync(Func<bool> holds, CancellationToken cancellationToken = default)
	{
		while (!holds())
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
		}
	}

	private Task<SftpHost> StartAsync(SftpProbe probe, ISshPathPolicy? policy = null, TimeProvider? time = null, CancellationToken cancellationToken = default) =>
		SftpHost.StartAsync(cancellationToken, new SftpHostSettings
		{
			Policy = policy,
			TimeProvider = time,
			Server = builder => _ = builder
				.AddMiddleware(SftpHost.OWNER, "sftp", probe)
				.UseApprover(SftpHost.OWNER, _trail)
				.ConfigureGovernance(governance => governance.AddAuditSink(SftpHost.OWNER, "trail", _trail)),
		});

	private sealed class Trail : ISshAuditSink, ISshApprover
	{
		private readonly ConcurrentQueue<SshAuditEvent> _events = new();
		private int _approvals;

		public IReadOnlyList<SshAuditEvent> Events => [.. _events];

		public int Approvals => Volatile.Read(ref _approvals);

		public bool Approves { get; set; } = true;

		public void Clear() => _events.Clear();

		public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
		{
			_events.Enqueue(auditEvent);

			return ValueTask.CompletedTask;
		}

		public ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _approvals);

			return ValueTask.FromResult(new SshApproval { Approved = Approves, Approver = "boss" });
		}
	}

	private sealed class SftpProbe : ISshServerMiddleware<SshSftpMiddlewareContext>
	{
		private readonly ConcurrentQueue<SshSftpMiddlewareContext> _seen = new();

		public IReadOnlyList<SshSftpMiddlewareContext> Seen => [.. _seen];

		public Action<SshSftpMiddlewareContext>? Sees { get; set; }

		public bool Refuses { get; set; }

		public bool Throws { get; set; }

		public bool Hangs { get; set; }

		public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public async ValueTask InvokeAsync(SshSftpMiddlewareContext context, SshMiddlewareNext<SshSftpMiddlewareContext> next, CancellationToken cancellationToken = default)
		{
			_seen.Enqueue(context);
			Sees?.Invoke(context);
			_ = Entered.TrySetResult();

			if (Hangs)
			{
				await new TaskCompletionSource().Task.ConfigureAwait(false);
			}

			if (Throws)
			{
				throw new InvalidOperationException("The middleware failed.");
			}

			if (!Refuses)
			{
				await next(context, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private sealed class Named<TContext>(string name, List<string> ran) : ISshServerMiddleware<TContext>
		where TContext : SshServerContext
	{
		public ValueTask InvokeAsync(TContext context, SshMiddlewareNext<TContext> next, CancellationToken cancellationToken = default)
		{
			ran.Add(name);

			return next(context, cancellationToken);
		}
	}

	private sealed class Marking : ISshServerMiddleware<SshLoginMiddlewareContext>
	{
		public ValueTask InvokeAsync(SshLoginMiddlewareContext context, SshMiddlewareNext<SshLoginMiddlewareContext> next, CancellationToken cancellationToken = default)
		{
			context.Items.Set(typeof(Marking), context.User.UserName);

			return next(context, cancellationToken);
		}
	}
}
