// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Each state takes only its requests, at no more than their rates; a violation ends the connection.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StateMachineTests
{
	// The states of the table, in the order of its columns:
	// H no hello yet, N before the first key exchange, E a first key exchange runs, K keyed, U keyed and a user named,
	// R rekey before login, L logged in, X rekey after login, C closing before login, V a request being verified,
	// P an interactive prompt at the client, Z closing after login.
	private const string STATES = "HNEKURLXCVPZ";

	// The requests and the states that take them.
	private static readonly Dictionary<SshMonitorMessageType, string> s_table = new()
	{
		[SshMonitorMessageType.Hello] = "H",
		[SshMonitorMessageType.KexInit] = "NKULVP",
		[SshMonitorMessageType.KexStart] = "NKULVP",
		[SshMonitorMessageType.KexMessage] = "ERX",
		[SshMonitorMessageType.AuthBegin] = "KUP",
		[SshMonitorMessageType.AuthKeyQuery] = "UP",
		[SshMonitorMessageType.AuthPublicKey] = "UP",
		[SshMonitorMessageType.AuthHostBased] = "UP",
		[SshMonitorMessageType.AuthPassword] = "UP",
		[SshMonitorMessageType.AuthInteractive] = "UP",
		[SshMonitorMessageType.AuthInteractiveAnswer] = "P",
		[SshMonitorMessageType.AuthGss] = "UP",
		[SshMonitorMessageType.AuthCustom] = "UP",
		[SshMonitorMessageType.OpenSession] = "LX",
		[SshMonitorMessageType.OpenConnect] = "LX",
		[SshMonitorMessageType.Listen] = "LX",
		[SshMonitorMessageType.CancelListen] = "LX",
		[SshMonitorMessageType.SessionRequest] = "LX",
		[SshMonitorMessageType.Sftp] = "LX",
		[SshMonitorMessageType.AgentForward] = "LX",
		[SshMonitorMessageType.X11Forward] = "LX",
		[SshMonitorMessageType.ResumableOpen] = "LX",
		[SshMonitorMessageType.Attach] = "LX",
		[SshMonitorMessageType.TransportLost] = "LX",
		[SshMonitorMessageType.Service] = "LX",
		[SshMonitorMessageType.HostKeyProof] = "LX",
		[SshMonitorMessageType.Data] = "LX",
		[SshMonitorMessageType.Credit] = "LX",
		[SshMonitorMessageType.Close] = "LXZ",
		[SshMonitorMessageType.GlobalReply] = "LXZ",
		[SshMonitorMessageType.Span] = "LXZ",
		[SshMonitorMessageType.Report] = "NEKURLXCVPZ",
		[SshMonitorMessageType.Authorize] = "LX",
		[SshMonitorMessageType.Disconnect] = STATES,
	};

	public static TheoryData<byte, char> EveryRequestInEveryState
	{
		get
		{
			TheoryData<byte, char> data = [];

			foreach (SshMonitorMessageType type in Enum.GetValues<SshMonitorMessageType>())
			{
				foreach (char state in STATES)
				{
					data.Add((byte)type, state);
				}
			}

			return data;
		}
	}

	// A request as it starts something; the samples of GSS and custom methods are continuations.
	private static SshMonitorMessage Request(SshMonitorMessageType type) => type switch
	{
		SshMonitorMessageType.AuthGss => new SshMonitorAuthGss { Step = SshMonitorGssStep.Start },
		SshMonitorMessageType.AuthCustom => new SshMonitorAuthCustom { Method = "none" },
		_ => MonitorSamples.Of(type),
	};

	private static SshMonitorStateMachine In(char state, TimeProvider? time = null)
	{
		SshMonitorStateMachine machine = new(time ?? new ManualTimeProvider());

		if (state == 'H')
		{
			return machine;
		}

		Take(machine, SshMonitorMessageType.Hello);

		if (state == 'C')
		{
			machine.Close();
		}

		if (state is 'C' or 'N')
		{
			return machine;
		}

		Take(machine, SshMonitorMessageType.KexStart);

		if (state == 'E')
		{
			return machine;
		}

		machine.CompleteKeyExchange();

		if (state == 'K')
		{
			return machine;
		}

		Take(machine, SshMonitorMessageType.AuthBegin);

		switch (state)
		{
			case 'R':
				Take(machine, SshMonitorMessageType.KexStart);
				break;
			case 'V':
				Take(machine, SshMonitorMessageType.AuthPassword);
				break;
			case 'P':
				Take(machine, SshMonitorMessageType.AuthInteractive);
				machine.AwaitClient();
				break;
			case 'L' or 'X' or 'Z':
				Take(machine, SshMonitorMessageType.AuthPassword);
				Assert.True(machine.CompleteLogin("anna"));
				break;
			default:
				break;
		}

		if (state == 'X')
		{
			Take(machine, SshMonitorMessageType.KexStart);
		}
		else if (state == 'Z')
		{
			machine.Close();
		}

		return machine;
	}

	private static void Take(SshMonitorStateMachine machine, SshMonitorMessageType type) =>
		Assert.Equal(SshMonitorViolation.None, machine.Admit(Request(type)));

	// The table names every request, and only the listed states take each; replies are no request in any state.
	[Theory]
	[MemberData(nameof(EveryRequestInEveryState))]
	[Trait("Case", "TC-MONITOR-017")]
	public void Request_IsTakenOnlyInItsStates(byte type, char state)
	{
		SshMonitorMessageType request = (SshMonitorMessageType)type;
		bool expected = s_table.TryGetValue(request, out string? states) && states.Contains(state, StringComparison.Ordinal);
		SshMonitorStateMachine machine = In(state);

		SshMonitorViolation violation = machine.Admit(Request(request));

		Assert.Equal(expected ? SshMonitorViolation.None : SshMonitorViolation.OutOfState, violation);

		if (!expected)
		{
			Assert.Equal(SshMonitorState.Closing, machine.State);
		}
	}

	// Every message the network process may send has a row.
	[Fact]
	[Trait("Case", "TC-MONITOR-018")]
	public void Table_NamesEveryRequestOfTheCatalog()
	{
		IEnumerable<SshMonitorMessageType> requests = Enum.GetValues<SshMonitorMessageType>()
			.Where(static type => (SshMonitorCatalog.Find(type)!.Sender & SshMonitorSender.NetworkProcess) != 0);

		Assert.Equal(requests.Order(), s_table.Keys.Order());
	}

	// Only the monitor logs a client in, and only as the result of a request being verified; it is told no, not thrown at.
	[Theory]
	[InlineData('H')]
	[InlineData('N')]
	[InlineData('E')]
	[InlineData('K')]
	[InlineData('U')]
	[InlineData('P')]
	[InlineData('R')]
	[InlineData('L')]
	[InlineData('C')]
	[Trait("Case", "TC-MONITOR-019")]
	public void Login_OutOfOrder_IsNotTaken(char state) => Assert.False(In(state).CompleteLogin("anna"));

	// A kind of request is taken up to its burst and again after time passes.
	[Theory]
	[InlineData((byte)SshMonitorMessageType.KexInit, 'K')]
	[InlineData((byte)SshMonitorMessageType.AuthPassword, 'U')]
	[InlineData((byte)SshMonitorMessageType.OpenSession, 'L')]
	[InlineData((byte)SshMonitorMessageType.SessionRequest, 'L')]
	[InlineData((byte)SshMonitorMessageType.Attach, 'L')]
	[InlineData((byte)SshMonitorMessageType.Service, 'L')]
	[InlineData((byte)SshMonitorMessageType.HostKeyProof, 'L')]
	[InlineData((byte)SshMonitorMessageType.Report, 'L')]
	[Trait("Case", "TC-MONITOR-020")]
	public void Request_OverItsRate_IsAViolation(byte type, char state)
	{
		SshMonitorMessageType request = (SshMonitorMessageType)type;
		SshMonitorRate limit = SshMonitorRates.LimitOf(request);
		ManualTimeProvider time = new();
		SshMonitorRates rates = new(time);

		for (int taken = 0; taken < limit.Burst && rates.TryTake(request); taken++)
		{
		}

		Assert.False(rates.TryTake(request));
		time.Advance(TimeSpan.FromSeconds(2 / limit.PerSecond));
		Assert.True(rates.TryTake(request));

		SshMonitorStateMachine machine = In(state);
		SshMonitorViolation last = SshMonitorViolation.None;

		for (int taken = 0; taken <= limit.Burst && last == SshMonitorViolation.None; taken++)
		{
			last = machine.Admit(Request(request));
			machine.CompleteRequest();
		}

		Assert.Equal(SshMonitorViolation.OverRate, last);
		Assert.Equal(SshMonitorState.Closing, machine.State);
	}

	// A request out of state closes the connection, is audited as denied, counts against the address and ends the
	// process, once; no name of a user is counted.
	[Fact]
	[Trait("Case", "TC-MONITOR-021")]
	public async Task Violation_IsAuditedCountedAndEndsTheProcessOnce()
	{
		Recorder recorder = new();
		int killed = 0;
		SshMonitorStateMachine machine = In('K');
		IPEndPoint address = new(IPAddress.Loopback, 1);
		SshMonitorGate gate = new(machine, recorder, recorder, address, () => killed++);
		using MemoryStream channel = new([.. MonitorSamples.Encode(MonitorSamples.Of(SshMonitorMessageType.OpenSession))]);

		SshMonitorMessage? taken = await gate.ReceiveAsync(channel, TestContext.Current.CancellationToken);
		await gate.ViolateAsync(SshMonitorViolation.Malformed, type: null);

		Assert.Null(taken);
		Assert.Equal(1, killed);
		Assert.Equal(SshMonitorState.Closing, machine.State);
		SshAuditEvent audited = Assert.Single(recorder.Events);
		Assert.Equal(SshAuditOutcome.Denied, audited.Outcome);
		Assert.Equal("OutOfState", audited.Properties["violation"]);
		Assert.Equal("OpenSession", audited.Properties["request"]);
		(SshAuthenticationAttempt attempt, SshServerAuthenticationDecision outcome) = Assert.Single(recorder.Attempts);
		Assert.Equal(address, attempt.RemoteEndPoint);
		Assert.Null(attempt.UserName);
		Assert.Equal(SshServerAuthenticationDecision.Rejected, outcome);
	}

	// Bytes that are no message are a violation like any other.
	[Fact]
	[Trait("Case", "TC-MONITOR-022")]
	public async Task MalformedRequest_IsAViolation()
	{
		Recorder recorder = new();
		bool killed = false;
		SshMonitorGate gate = new(In('L'), recorder, guard: null, remoteEndPoint: null, () => killed = true);
		using MemoryStream channel = new(MonitorSamples.Frame(SshMonitorMessageType.OpenSession, [1]));

		Assert.Null(await gate.ReceiveAsync(channel, TestContext.Current.CancellationToken));

		Assert.True(killed);
		Assert.Equal("Malformed", Assert.Single(recorder.Events).Properties["violation"]);
	}

	// A request in order is handed on, and the end of the channel is no violation.
	[Fact]
	[Trait("Case", "TC-MONITOR-023")]
	public async Task RequestInOrder_IsHandedOn()
	{
		bool killed = false;
		SshMonitorGate gate = new(In('L'), audit: null, guard: null, remoteEndPoint: null, () => killed = true);
		using MemoryStream channel = new(MonitorSamples.Encode(MonitorSamples.Of(SshMonitorMessageType.OpenSession)));

		Assert.IsType<SshMonitorOpenSession>(await gate.ReceiveAsync(channel, TestContext.Current.CancellationToken));
		Assert.Null(await gate.ReceiveAsync(channel, TestContext.Current.CancellationToken));

		Assert.False(killed);
	}

	// A key exchange the client starts while its password is checked does not stop the login; a disconnect does, without
	// an exception in the monitor.
	[Theory]
	[InlineData((byte)SshMonitorMessageType.KexStart, true)]
	[InlineData((byte)SshMonitorMessageType.Disconnect, false)]
	[Trait("Case", "TC-MONITOR-024")]
	public void Login_AfterAPipelinedRequest_AnswersWithoutThrowing(byte type, bool loggedIn)
	{
		SshMonitorStateMachine machine = In('V');
		Take(machine, (SshMonitorMessageType)type);

		Assert.Equal(loggedIn, machine.CompleteLogin("anna"));
		Assert.Equal(loggedIn ? SshMonitorState.LoggedIn : SshMonitorState.Closing, machine.State);
	}

	// The name cannot change while it is verified, and the login is for that name alone.
	[Fact]
	[Trait("Case", "TC-MONITOR-025")]
	public void Login_IsBoundToTheNameThatWasVerified()
	{
		SshMonitorStateMachine machine = In('V');

		Assert.False(machine.CompleteLogin("root"));
		Assert.Equal(SshMonitorViolation.OutOfState, machine.Admit(new SshMonitorAuthBegin { UserName = "root", ServiceName = "ssh-connection" }));
		Assert.Equal("anna", machine.UserName);
		Assert.False(machine.CompleteLogin("anna"));
	}

	// An answer or a token continues only a conversation of its own method that waits for the client.
	[Fact]
	[Trait("Case", "TC-MONITOR-026")]
	public void Continuation_IsTakenOnlyWhenItsConversationWaits()
	{
		SshMonitorAuthGss token = new() { Step = SshMonitorGssStep.Token, Data = [1] };

		Assert.Equal(SshMonitorViolation.OutOfState, In('U').Admit(token));
		Assert.Equal(SshMonitorViolation.OutOfState, In('P').Admit(token));

		SshMonitorStateMachine machine = In('U');
		Take(machine, SshMonitorMessageType.AuthGss);
		machine.AwaitClient();

		Assert.Equal(SshMonitorViolation.None, machine.Admit(token));
		Assert.Equal(SshMonitorViolation.OutOfState, machine.Admit(token));
	}

	// After a violation, and after a disconnect before the hello, nothing is taken, not even what ends things.
	[Theory]
	[InlineData('H', (byte)SshMonitorMessageType.Disconnect)]
	[InlineData('L', (byte)SshMonitorMessageType.Hello)]
	[Trait("Case", "TC-MONITOR-027")]
	public void Ended_TakesNothingMore(char state, byte first)
	{
		SshMonitorStateMachine machine = In(state);
		_ = machine.Admit(Request((SshMonitorMessageType)first));

		foreach (SshMonitorMessageType type in s_table.Keys)
		{
			Assert.NotEqual(SshMonitorViolation.None, machine.Admit(Request(type)));
		}
	}

	// A channel that fails is handled as a violation is.
	[Fact]
	[Trait("Case", "TC-MONITOR-028")]
	public async Task ChannelFailure_IsAViolation()
	{
		Recorder recorder = new();
		int killed = 0;
		SshMonitorGate gate = new(In('L'), recorder, recorder, remoteEndPoint: null, () => killed++);
		using FailingStream channel = new();

		Assert.Null(await gate.ReceiveAsync(channel, TestContext.Current.CancellationToken));

		Assert.Equal(1, killed);
		Assert.Equal("ChannelFailed", Assert.Single(recorder.Events).Properties["violation"]);
		_ = Assert.Single(recorder.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-MONITOR-028")]
	public async Task ChannelFailureAfterADisconnect_IsNotCountedAgainstTheClient()
	{
		Recorder recorder = new();
		SshMonitorStateMachine states = In('L');
		Assert.Equal(SshMonitorViolation.None, states.Admit(MonitorSamples.Of(SshMonitorMessageType.Disconnect)));
		SshMonitorGate gate = new(states, recorder, recorder, remoteEndPoint: null, static () => { });
		using FailingStream channel = new();

		Assert.Null(await gate.ReceiveAsync(channel, TestContext.Current.CancellationToken));

		_ = Assert.Single(recorder.Events);
		Assert.Empty(recorder.Attempts);
	}

	// A process that cannot be ended is still audited and counted, and nothing more of it is handed on.
	[Fact]
	[Trait("Case", "TC-MONITOR-029")]
	public async Task Violation_WhenKillThrows_IsStillAuditedAndCounted()
	{
		Recorder recorder = new();
		SshMonitorGate gate = new(In('L'), recorder, recorder, remoteEndPoint: null, static () => throw new InvalidOperationException("gone"));
		using MemoryStream channel = new(MonitorSamples.Encode(MonitorSamples.Of(SshMonitorMessageType.OpenSession)));

		await gate.ViolateAsync(SshMonitorViolation.OutOfState, type: null);

		Assert.Equal("failed", Assert.Single(recorder.Events).Properties["kill"]);
		_ = Assert.Single(recorder.Attempts);
		Assert.False(recorder.Cancelled);
		Assert.Null(await gate.ReceiveAsync(channel, TestContext.Current.CancellationToken));
	}

	private sealed class FailingStream : MemoryStream
	{
		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			ValueTask.FromException<int>(new IOException("The pipe is broken."));
	}

	private sealed class Recorder : ISshAuditRecorder, ISshAttemptGuard
	{
		public List<SshAuditEvent> Events { get; } = [];

		public List<(SshAuthenticationAttempt Attempt, SshServerAuthenticationDecision Outcome)> Attempts { get; } = [];

		public bool Cancelled { get; private set; }

		public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default)
		{
			Cancelled = cancellationToken.IsCancellationRequested;
			Events.Add(auditEvent);

			return ValueTask.FromResult(true);
		}

		public ValueTask<SshAttemptVerdict> CheckAsync(SshAuthenticationAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshAttemptVerdict(Allowed: true, TimeSpan.Zero));

		public ValueTask RecordAsync(SshAuthenticationAttempt attempt, SshServerAuthenticationDecision outcome, CancellationToken cancellationToken = default)
		{
			Attempts.Add((attempt, outcome));

			return ValueTask.CompletedTask;
		}
	}
}
