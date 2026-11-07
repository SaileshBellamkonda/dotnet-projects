// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;
using static GoldBull.NetTiller.Governance.AuditChain.ChainRig;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of the hash-chained audit in a container with the real client of NetTiller and scripted devices: the audit filter of the core calls the sink that the verb registered for every operation, the chain holds the records of the operation (and the record of its
/// start when the domain fails closed) with the dry-run marker, never the text of a command, the two credential domains of the container write one chain, a domain that fails closed refuses an operation that its audit cannot record, a domain that fails open
/// does not, a destination that hangs is refused at the bound of the sink, and parallel operations make one chain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sink owns the destination and disposes it with the container; the tests read what it holds in memory.")]
public sealed class HashChainedAuditClientTests
{
	private const string CANARY = "canary-4711";

	private const string REFUSED = "The operation was refused because its start could not be recorded in the audit trail (the audit fails closed). Nothing was sent to the device.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static Task<CommandResult> Run(INetTillerClient client, string host, string command, bool dryRun = false, string? deviceType = null) =>
		client.SendCommandAsync(Target(host, deviceType), command, dryRun ? new CommandOptions { DryRun = true } : null, Ct);

	/// <summary>
	/// Verifies that a command sent through the real client of a domain that fails open is audited by the sink that the verb registered: one record, of the successful operation, chained from the genesis, with the host, the transport and the actor of the call, and
	/// that the text of the command (a canary that was written to the device) is nowhere in the destination.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnADomainThatFailsOpen_WritesOneRecordAndNeverTheCommand()
	{
		// Arrange
		ScriptedStream destination = new();
		using ChainRig rig = new(() => destination);

		// Act
		_ = await Run(rig.Client, "router-1.example.net", $"hostname {CANARY}");
		string text = Text(destination);
		string line = Assert.Single(Lines(destination));

		// Assert
		Assert.Contains(rig.Ssh.Writes, static write => write.Contains(CANARY, StringComparison.Ordinal));
		Assert.DoesNotContain(CANARY, text, StringComparison.Ordinal);
		Assert.Equal("0", ValueOf(line, "index"));
		Assert.Equal(GENESIS, ValueOf(line, "previousHash"));
		Assert.Equal("SendCommand", ValueOf(line, "kind"));
		Assert.Equal("Succeeded", ValueOf(line, "outcome"));
		Assert.Equal("router-1.example.net", ValueOf(line, "host"));
		Assert.Equal("alice", ValueOf(line, "actor"));
		Assert.Equal("1", ValueOf(line, "commandCount"));
		Assert.Equal("false", ValueOf(line, "isDryRun"));
		Assert.Equal("null", ValueOf(line, "credentialDomain"));
		Assert.True(AuditChainVerifier.Verify([line]).IsValid);
	}

	/// <summary>
	/// Verifies that a domain that fails closed has the record of the start before the record of the end, in one chain that verifies, and that the sink answered both: the operation ran.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnADomainThatFailsClosed_WritesTheStartAndTheEnd()
	{
		// Arrange
		ScriptedStream destination = new();
		using ChainRig rig = new(() => destination, AuditFailureMode.FailClosed);

		// Act
		CommandResult result = await Run(rig.Client, "router-1.example.net", "hostname");
		string[] lines = Lines(destination);

		// Assert
		Assert.Equal("lab", result.Output);
		Assert.Equal(["Started", "Succeeded"], lines.Select(static line => ValueOf(line, "outcome")));
		Assert.Equal(["0", "1"], lines.Select(static line => ValueOf(line, "index")));
		Assert.Equal("0", ValueOf(lines[0], "durationTicks"));
		Assert.True(AuditChainVerifier.Verify(lines).IsValid);
		Assert.Equal(2, rig.Status.Head.Count);
		Assert.Equal(0, rig.Status.DroppedRecords);
	}

	/// <summary>
	/// Verifies that the dry-run marker reaches the chain: a dry run (a dry run writes none of its text to the device) has the marker true on both its records, a real send has it false, and the canary text is in no record of either.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ForADryRunAndARealSend_MarksTheDryRunOnItsRecordsOnly()
	{
		// Arrange
		ScriptedStream destination = new();
		using ChainRig rig = new(() => destination, AuditFailureMode.FailClosed);

		// Act
		CommandResult dry = await Run(rig.Client, "router-1.example.net", $"hostname {CANARY}-dry", dryRun: true);
		_ = await Run(rig.Client, "router-1.example.net", $"hostname {CANARY}-real");
		string[] lines = Lines(destination);

		// Assert
		Assert.True(dry.IsDryRun);
		Assert.DoesNotContain(rig.Ssh.Writes, static write => write.Contains(CANARY + "-dry", StringComparison.Ordinal));
		Assert.Equal(["true", "true", "false", "false"], lines.Select(static line => ValueOf(line, "isDryRun")));
		Assert.Equal(["Started", "Succeeded", "Started", "Succeeded"], lines.Select(static line => ValueOf(line, "outcome")));
		Assert.DoesNotContain(CANARY, Text(destination), StringComparison.Ordinal);
		Assert.True(AuditChainVerifier.Verify(lines).IsValid);
	}

	/// <summary>
	/// Verifies that the credential domains of a container write one chain: an operation of the default domain and one of the <c>lab</c> domain are two records of the same chain, each with its own domain and transport.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_FromTwoCredentialDomains_WritesOneChain()
	{
		// Arrange
		ScriptedStream destination = new();
		using ChainRig rig = new(() => destination);

		// Act
		_ = await Run(rig.Client, "router-1.example.net", "hostname");
		_ = await Run(rig.LabClient, "router-2.example.net", "show clock", deviceType: "cisco_ios");
		string[] lines = Lines(destination);

		// Assert
		Assert.Equal(["null", LAB], lines.Select(static line => ValueOf(line, "credentialDomain")));
		Assert.Equal(["ssh", "telnet"], lines.Select(static line => ValueOf(line, "transport")));
		Assert.Equal(["0", "1"], lines.Select(static line => ValueOf(line, "index")));
		Assert.True(AuditChainVerifier.Verify(lines).IsValid);
	}

	/// <summary>
	/// Verifies that a domain that fails closed refuses an operation whose start the chain cannot record: the caller gets the fixed text, nothing was opened or sent, the sink is faulted and the failure is counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnADomainThatFailsClosed_IsRefusedWhenTheDestinationFails()
	{
		// Arrange
		ScriptedStream destination = new() { Failure = static _ => new IOException("disk full") };
		using ChainRig rig = new(() => destination, AuditFailureMode.FailClosed);

		// Act
		NetTillerException refusal = await Assert.ThrowsAsync<NetTillerException>(() => Run(rig.Client, "router-1.example.net", "hostname"));

		// Assert
		Assert.Equal(REFUSED, refusal.Message);
		Assert.Empty(rig.Ssh.Transports);
		Assert.Empty(rig.Ssh.Writes);
		Assert.True(rig.Status.IsFaulted);
		Assert.Equal(1, rig.Status.DroppedRecords);
		Assert.Empty(Lines(destination));
	}

	/// <summary>
	/// Verifies that a domain that fails open runs an operation whose record the chain cannot write: the result reaches the caller, the failure is counted, the sink is faulted and no record is written, and the core logs the failure of the sink once (event 11000), which is
	/// how a host that fails open learns that its audit is not written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnADomainThatFailsOpen_RunsWhenTheDestinationFailsAndTheCoreLogsTheFailure()
	{
		// Arrange
		ScriptedStream destination = new() { Failure = static _ => new IOException("disk full") };
		LogCapture log = new();
		using ChainRig rig = new(() => destination, log: log);

		// Act
		CommandResult result = await Run(rig.Client, "router-1.example.net", "hostname");

		// Assert
		Assert.Equal("lab", result.Output);
		Assert.True(rig.Status.IsFaulted);
		Assert.Equal(1, rig.Status.DroppedRecords);
		Assert.Empty(Lines(destination));
		Assert.Single(log.Entries, static entry => entry.EventId == 11000 && entry.Level == LogLevel.Warning);
	}

	/// <summary>
	/// Verifies that a chain that is full is quiet for a domain that fails open: the operation whose record found no place runs, the event is counted, and the core logs nothing for it, because a full chain is back-pressure that the host sees in the status and not a failure
	/// of the destination.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheChainIsFullInADomainThatFailsOpen_RunsAndLogsNothing()
	{
		// Arrange
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		LogCapture log = new();
		using ChainRig rig = new(() => destination, maxPendingRecords: 1, sessionCloseTimeout: TimeSpan.FromHours(1), log: log);
		Task<CommandResult> first = Run(rig.Client, "router-1.example.net", "hostname");
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Act
		CommandResult second = await Run(rig.Client, "router-2.example.net", "hostname").WaitAsync(TimeSpan.FromSeconds(30), Ct);
		_ = hold.TrySetResult();
		CommandResult firstResult = await first.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal("lab", second.Output);
		Assert.Equal("lab", firstResult.Output);
		Assert.Equal(1, rig.Status.DroppedRecords);
		Assert.DoesNotContain(log.Entries, static entry => entry.EventId == 11000);
		Assert.Single(Lines(destination));
	}

	/// <summary>
	/// Verifies that the container disposes the destination of the chain when it is disposed, once, after the records that were written: the stream is not left open to the garbage collector.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThenTheContainerIsDisposed_DisposesTheDestinationOnce()
	{
		// Arrange
		ScriptedStream destination = new();
		ChainRig rig = new(() => destination);
		_ = await Run(rig.Client, "router-1.example.net", "hostname");
		int disposedBefore = destination.Disposals;

		// Act
		rig.Dispose();

		// Assert
		Assert.Equal(0, disposedBefore);
		Assert.Equal(1, destination.Disposals);
		Assert.Single(Lines(destination));
	}

	/// <summary>
	/// Verifies the limit of pending records through the configuration and the client: with a limit of one and a record held in the destination, a second operation of a domain that fails closed is refused (its start finds the chain full) while the first, whose start is
	/// being written, goes on when the destination lets go; the full chain is counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheChainIsFull_RefusesTheSecondOperationOfADomainThatFailsClosed()
	{
		// Arrange
		TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedStream destination = new() { Hold = hold };
		using ChainRig rig = new(() => destination, AuditFailureMode.FailClosed, maxPendingRecords: 1);
		Task<CommandResult> first = Run(rig.Client, "router-1.example.net", "hostname");
		await destination.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Act
		NetTillerException refusal = await Assert.ThrowsAsync<NetTillerException>(() => Run(rig.Client, "router-2.example.net", "hostname"));
		_ = hold.TrySetResult();
		CommandResult result = await first.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal(REFUSED, refusal.Message);
		Assert.Equal("lab", result.Output);
		Assert.Equal(1, rig.Status.DroppedRecords);
		Assert.Single(rig.Ssh.Transports);
		Assert.True(AuditChainVerifier.Verify(Lines(destination)).IsValid);
	}

	/// <summary>
	/// Verifies that a destination that hangs while it is opened does not hang the operation of a domain that fails closed: the sink returns its task at once, so the bound of the sinks (the close timeout of the sessions, on the fake clock) refuses the operation with the
	/// fixed text and nothing is sent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheDestinationHangsWhileItIsOpened_IsRefusedAtTheBound()
	{
		// Arrange
		using ManualResetEventSlim release = new();
		ScriptedStream destination = new();
		using ChainRig rig = new(
			() =>
			{
				_ = release.Wait(TimeSpan.FromSeconds(60));
				return destination;
			},
			AuditFailureMode.FailClosed);
		Task<CommandResult> operation = Task.Run(() => Run(rig.Client, "router-1.example.net", "hostname"), Ct);

		// Act
		try
		{
			// The bound is a timer on the fake clock that exists only once the sink has not answered at once, and the client is first resolved on a pool thread (cold: JIT and every driver assembly): advancing before the timer exists spends the whole pass budget of the advance loop at once and nothing advances the clock afterwards.
			for (int i = 0; i < 30_000 && rig.Time.LiveTimerCount < 1 && !operation.IsCompleted; i++)
			{
				await Task.Delay(1, Ct);
			}

			Assert.True(rig.Time.LiveTimerCount >= 1, operation.IsCompleted ? "The operation completed before the bound timer was created." : "The bound timer was never created.");
			await rig.Time.AdvanceUntilCompletedAsync(operation, TimeSpan.FromSeconds(30)).WaitAsync(TimeSpan.FromSeconds(60), Ct);
			NetTillerException refusal = await Assert.ThrowsAsync<NetTillerException>(() => operation.WaitAsync(TimeSpan.FromSeconds(60), Ct));

			// Assert
			Assert.Equal(REFUSED, refusal.Message);
			Assert.Empty(rig.Ssh.Transports);
		}
		finally
		{
			release.Set();
		}
	}

	/// <summary>
	/// Verifies that parallel operations of both domains, which all fail closed, make one chain: twice as many records as operations, no gap and no repeat in the index (the chain verifies), every sequence number of the core once, nothing dropped.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_FromManyOperationsAtOnce_MakesOneChainWithoutAGapOrARepeat()
	{
		// Arrange
		ScriptedStream destination = new();
		using ChainRig rig = new(() => destination, AuditFailureMode.FailClosed, sessionCloseTimeout: TimeSpan.FromHours(1), readTimeout: TimeSpan.FromHours(1));

		// Act
		await Task.WhenAll(Enumerable.Range(0, 32).Select(number => Task.Run(() => number % 2 == 0 ? Run(rig.Client, $"router-{number}.example.net", "hostname") : Run(rig.LabClient, $"router-{number}.example.net", "show clock", deviceType: "cisco_ios"), Ct)));
		string[] lines = Lines(destination);
		AuditChainVerification verification = AuditChainVerifier.Verify(lines);

		// Assert
		Assert.Equal(64, lines.Length);
		Assert.True(verification.IsValid);
		Assert.Equal(64, verification.Head.Count);
		Assert.Equal(32, lines.Count(static line => ValueOf(line, "outcome") == "Started"));
		Assert.Equal(32, lines.Count(static line => ValueOf(line, "outcome") == "Succeeded"));
		Assert.Equal(64, lines.Select(static line => ValueOf(line, "sequence")).Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(0, rig.Status.DroppedRecords);
		Assert.Equal(verification.Head, rig.Status.Head);
	}
}
