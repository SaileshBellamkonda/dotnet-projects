// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy.Doubles;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Held requests and who may release them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ApprovalTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ApprovalTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-POLICY-020")]
	public async Task HeldCommand_StartsOnlyAfterAcceptanceWhichIsRecorded()
	{
		ManualTimeProvider time = new();
		GatedApprover approver = new();
		await using PolicyServer server = await StartHoldingAsync(approver, time);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		Task<bool> reply = await HoldAsync(peer, "deploy");
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		time.Advance(TimeSpan.FromSeconds(10));
		Assert.Empty(server.Commands.Started);
		approver[0].Accept("bob");

		Assert.True(await reply);
		Assert.Equal(["deploy"], server.Commands.Started);
		await Waiting.UntilAsync(
			() => server.Audit.Events.Any(static record => record.Type == SshAuditEventTypes.POLICY_DECISION && record.Properties.Values.Contains("bob")),
			Token);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-POLICY-021")]
	public async Task RefusingOrFailingApprover_Denies(bool fails)
	{
		GatedApprover approver = new();
		await using PolicyServer server = await StartHoldingAsync(approver);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		Task<bool> reply = await HoldAsync(peer, "deploy");
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		if (fails)
		{
			approver[0].Answer.SetException(new InvalidOperationException("The double fails."));
		}
		else
		{
			approver[0].Answer.SetResult(new SshApproval { Approved = false, Approver = "bob" });
		}

		Assert.False(await reply);
		Assert.Empty(server.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-022")]
	public async Task UnansweredRequest_IsDeniedAfterFiveMinutesAndStaysDenied()
	{
		ManualTimeProvider time = new();
		GatedApprover approver = new();
		await using PolicyServer server = await StartHoldingAsync(approver, time);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		Task<bool> reply = await HoldAsync(peer, "deploy");
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		time.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1));
		Assert.False(reply.IsCompleted);
		time.Advance(TimeSpan.FromSeconds(1));

		Assert.False(await reply);
		Assert.True(approver[0].Cancelled.IsCancellationRequested);
		approver[0].Accept();
		Assert.False(await peer.GlobalAsync("made-up@tests.invalid", default, Token));
		Assert.Empty(server.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-023")]
	public async Task AcceptanceByTheRequester_IsRefusedAndTheRequestStaysHeld()
	{
		ManualTimeProvider time = new();
		GatedApprover approver = new();
		await using PolicyServer server = await StartHoldingAsync(approver, time);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		Task<bool> reply = await HoldAsync(peer, "deploy");
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		approver[0].Accept(PolicyServer.USER);

		await Waiting.UntilAsync(() => Recorded(server, SshAuditOutcome.Denied, "self"), Token);
		await Task.Delay(200, Token);
		Assert.False(reply.IsCompleted);
		Assert.Empty(server.Commands.Started);
		time.Advance(TimeSpan.FromMinutes(5));
		Assert.False(await reply);
		Assert.Empty(server.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-024")]
	public async Task Approval_IsForOneCommandOfOneSessionOnce()
	{
		GatedApprover approver = new();
		await using PolicyServer server = await StartHoldingAsync(approver);
		await using PolicyPeer first = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		await using PolicyPeer second = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		Task<bool> approved = await HoldAsync(first, "deploy");
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);
		approver[0].Accept();
		Assert.True(await approved);

		Task<bool> longer = await HoldAsync(first, "deploy --force");
		Task<bool> elsewhere = await HoldAsync(second, "deploy");
		Task<bool> again = await HoldAsync(first, "deploy");

		await Waiting.UntilAsync(() => approver.Calls == 4, Token);
		Assert.False(longer.IsCompleted || elsewhere.IsCompleted || again.IsCompleted);
		Assert.Equal(["deploy"], server.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-025")]
	public async Task RequesterThatLeaves_CancelsTheApproval()
	{
		GatedApprover approver = new();
		await using PolicyServer server = await StartHoldingAsync(approver);
		PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		_ = await HoldAsync(peer, "deploy");
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		await peer.DisposeAsync();

		await Waiting.UntilAsync(() => approver[0].Cancelled.IsCancellationRequested, Token);
		approver[0].Accept();
		await Task.Delay(200, Token);
		Assert.Empty(server.Commands.Started);
	}

	private Task<PolicyServer> StartHoldingAsync(GatedApprover approver, TimeProvider? time = null) =>
		PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules
				.Session(SshSessionAccessKind.Login)
				.Session(SshSessionAccessKind.Command, effect: SshAccessRuleEffect.RequireApproval),
			builder => builder.UseApprover(PolicyServer.OWNER, approver),
			time);

	private async Task<Task<bool>> HoldAsync(PolicyPeer peer, string command)
	{
		ISshChannel channel = await peer.Connection.OpenChannelAsync("session", cancellationToken: Token);

		return channel.SendRequestAsync(SshSessionRequests.Command(command), Token).AsTask();
	}
}
