// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class ApprovalHookEndToEndTests
{
	/// <summary>
	/// Verifies the order of the two questions of an upload through the container: the session write gate is asked first and the approval hook second, each once, and the call then goes on.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderAGateAndAnApprovalHook_AsksTheGateFirst_ThenTheHook()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook" };
		LoggingGate gate = new(log, CommandPolicyDecision.Allow());
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook).AddSessionWriteGate(gate));
		ServiceProvider provider = Build(services);

		// Act
		// The scripted device has no file channel, so the transfer fails after both questions; the failure is neither the gate's nor the hook's.
		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => CallAsync(provider, DeviceOperationKind.TransferFile));

		// Assert
		Assert.Equal(["gate", "hook"], log.Events);
		Assert.DoesNotContain("approval", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("session write gate", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(DeviceOperationKind.TransferFile, Assert.Single(hook.Contexts).Kind);
		Assert.Equal(DeviceOperationKind.TransferFile, Assert.Single(gate.Requests).Operation!.Kind);
	}

	/// <summary>
	/// Verifies that an upload that the gate denies is refused with the fixed text of the gate through the container, that the hook is never asked, and that the refusal is audited as one denied operation with the reason code of the
	/// gate: nothing is opened and no lease is taken.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingGate_NeverAsksTheHook_AndIsAuditedAsOneDeniedOperation()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook" };
		RecordingAuditSink sink = new() { Log = log, Name = "audit" };
		LoggingGate gate = new(log, CommandPolicyDecision.Deny("gate.readonly"));
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook).AddSessionWriteGate(gate).AddAuditSink(sink));
		ServiceProvider provider = Build(services);

		// Act
		DeviceUnsupportedException refusal = await RefusedAsync(CallAsync(provider, DeviceOperationKind.TransferFile));

		// Assert
		Assert.Contains("refused by the session write gate (reason code: gate.readonly)", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(["gate", "audit"], log.Events);
		Assert.Empty(hook.Contexts);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.TransferFile, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("gate.readonly", auditEvent.ReasonCode);
		Assert.Empty(_farm.Factory.Connections);
		Assert.Empty(_leases.Requests);
	}

	/// <summary>
	/// Verifies that an upload that the gate denies reaches neither the approval hook nor an operation filter that was registered before the hook: the gate refuses it first.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingGate_NeverReachesTheHookOrTheOperationFilters()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook" };
		LoggingGate gate = new(log, CommandPolicyDecision.Deny("gate.readonly"));
		ServiceCollection services = NewServices();
		_ = services.AddSingleton(log);
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddOperationFilter<LoggingFilter>().AddApprovalHook(hook).AddSessionWriteGate(gate));
		ServiceProvider provider = Build(services);

		// Act
		_ = await RefusedAsync(CallAsync(provider, DeviceOperationKind.TransferFile));

		// Assert
		Assert.Equal(["gate"], log.Events);
	}

	/// <summary>
	/// Verifies that the order of the hook and the gate is unchanged for the operations whose writes a session asks the gate about: the approval hook is asked first, as the first of the filters, and the gate second, when the session
	/// writes.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceOperationKind.SendCommand)]
	[InlineData(DeviceOperationKind.SendConfig)]
	public async Task GatedOperations_UnderAGateAndAnApprovalHook_AskTheHookFirst_ThenTheGate(DeviceOperationKind kind)
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook" };
		LoggingGate gate = new(log, CommandPolicyDecision.Allow());
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook).AddSessionWriteGate(gate));
		ServiceProvider provider = Build(services);
		_farm.CiscoStartsPrivileged = true;

		// Act
		await CallAsync(provider, kind);

		// Assert
		Assert.Equal(["hook", "gate"], log.Events.Take(2));
		_ = Assert.Single(hook.Contexts);
		Assert.NotEmpty(gate.Requests);
	}
}
