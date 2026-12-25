// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Policy;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>What a connection makes of the answer of an approver, where the approver or the recorder misbehaves.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalsTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ApprovalsTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[Trait("Case", "TC-POLICY-021")]
	public async Task ApprovalThatIsNotRecorded_DoesNotCount(bool taken, bool throws)
	{
		SshServerApprovals approvals = With(new Answering(Accepted), new Recorder(taken, throws));

		SshApproval approval = await approvals.ApproveAsync(Asked(), Token);

		Assert.Equal(taken, approval.Approved);
	}

	// Neither one that never completes nor one that blocks its caller is waited for beyond the time limit.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-POLICY-022")]
	public async Task ApproverThatIgnoresItsToken_IsNotWaitedFor(bool blocks)
	{
		using ManualResetEventSlim released = new();
		TaskCompletionSource<SshApproval> never = new();
		Answering approver = new(() =>
		{
			if (blocks)
			{
				released.Wait(CancellationToken.None);
			}

			return never.Task;
		});
		SshServerApprovals approvals = With(approver, new Recorder(), TimeSpan.FromMilliseconds(50));

		try
		{
			SshApproval approval = await approvals.ApproveAsync(Asked(), Token).AsTask().WaitAsync(Token);

			Assert.False(approval.Approved);
		}
		finally
		{
			released.Set();
			never.SetResult(new SshApproval { Approved = true, Approver = "bob" });
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-POLICY-025")]
	public async Task RequestAlreadyGivenUp_IsNotAskedAbout(bool closed)
	{
		Answering approver = new(Accepted);
		SshServerApprovals approvals = With(approver, new Recorder());

		SshApproval approval = closed
			? await approvals.While(Task.CompletedTask).ApproveAsync(Asked(), Token)
			: await approvals.ApproveAsync(Asked(), new CancellationToken(canceled: true));

		Assert.False(approval.Approved);
		Assert.Equal(0, approver.Calls);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-021")]
	public async Task NoAnswerAtAll_Denies()
	{
		SshServerApprovals approvals = With(new Answering(static () => Task.FromResult<SshApproval>(null!)), new Recorder());

		Assert.False((await approvals.ApproveAsync(Asked(), Token)).Approved);
	}

	private static Task<SshApproval> Accepted() => Task.FromResult(new SshApproval { Approved = true, Approver = "bob" });

	private static SshServerApprovals With(ISshApprover approver, ISshAuditRecorder recorder, TimeSpan? timeout = null) =>
		new(approver, timeout ?? TimeSpan.FromMinutes(5), TimeProvider.System, recorder, new SshCommandRedaction(redactor: null, NullLogger.Instance), NullLogger.Instance);

	private static SshApprovalRequest Asked() => new(new SshAuthorizationRequest
	{
		Kind = SshAuthorizationKind.Login,
		User = new SshAuthenticatedUser { UserName = "alice", Methods = ["password"] },
	});

	private sealed class Answering(Func<Task<SshApproval>> answer) : ISshApprover
	{
		private int _calls;

		public int Calls => _calls;

		public ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _calls);

			return new ValueTask<SshApproval>(answer());
		}
	}

	private sealed class Recorder(bool taken = true, bool throws = false) : ISshAuditRecorder
	{
		public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default) =>
			throws ? throw new InvalidOperationException("The double fails.") : ValueTask.FromResult(taken);
	}
}
