// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="CommandPolicyEnforcer"/>, the check that the client makes next to the preflight: policies are asked in registration order and all must allow, the first denial wins with a fixed message that holds the
/// reason code only and is noted on the operation, and a policy that throws or answers nothing denies without a trace of what it threw.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandPolicyEnforcerTests
{
	private static string RefusalText(string code) => $"The request was refused by the command policy (reason code: {code}). Nothing was sent to the device.";

	/// <summary>
	/// Verifies that no policy is no check: no refusal comes back, whatever the commands are, and for both forms of the call.
	/// </summary>
	[Fact]
	public void Check_WithNoPolicy_ReturnsNoRefusal()
	{
		// Act
		DeviceUnsupportedException? ofSeveral = CommandPolicyEnforcer.Check([], PolicyContexts.OperationFor(DeviceOperationKind.SendCommands), ["reload", "write erase"]);
		DeviceUnsupportedException? ofOne = CommandPolicyEnforcer.Check([], PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), "reload");

		// Assert
		Assert.Null(ofSeveral);
		Assert.Null(ofOne);
	}

	/// <summary>
	/// Verifies that the arguments are checked.
	/// </summary>
	[Fact]
	public void Arguments_AreChecked()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicyEnforcer.Check(null!, PolicyContexts.OperationFor(DeviceOperationKind.SendCommands), ["a"]));
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicyEnforcer.Check([], PolicyContexts.OperationFor(DeviceOperationKind.SendCommands), (IReadOnlyList<string>)null!));
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicyEnforcer.Check(null!, PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), "a"));
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicyEnforcer.Check([], PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), (string)null!));
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicyEnforcer.Check([], null!, ["a"]));
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicyEnforcer.Check([], null!, "a"));
	}

	/// <summary>
	/// Verifies that a policy which allows gives no refusal and notes no denial on the operation, and that it is given the kind and the commands of the call.
	/// </summary>
	[Fact]
	public void Check_WhenThePolicyAllows_ReturnsNoRefusal_AndThePolicyGetsTheKindAndTheCommands()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		DeviceOperationContext operation = PolicyContexts.OperationFor(DeviceOperationKind.SendConfig);

		// Act
		DeviceUnsupportedException? refusal = CommandPolicyEnforcer.Check([policy], operation, ["interface Loopback1", "shutdown"]);

		// Assert
		Assert.Null(refusal);
		Assert.Null(operation.DenialReasonCode);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(policy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendConfig, kind);
		Assert.Equal(["interface Loopback1", "shutdown"], commands);
	}

	/// <summary>
	/// Verifies that the form of the call for one command gives the policy a list of that one command.
	/// </summary>
	[Fact]
	public void Check_ForOneCommand_GivesThePolicyAListOfOne()
	{
		// Arrange
		RecordingCommandPolicy policy = new();

		// Act
		DeviceUnsupportedException? refusal = CommandPolicyEnforcer.Check([policy], PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), "show version");

		// Assert
		Assert.Null(refusal);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(policy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendCommand, kind);
		Assert.Equal(["show version"], commands);
	}

	/// <summary>
	/// Verifies that a denial gives a <see cref="DeviceUnsupportedException"/> with the fixed message and the code of the policy, that the message names neither a command nor anything else, and that the code is noted on the
	/// operation, where the audit reads it.
	/// </summary>
	[Fact]
	public void Check_WhenThePolicyDenies_ReturnsTheFixedMessage_AndNotesTheCodeOnTheOperation()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("read-only.write") };
		DeviceOperationContext operation = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);

		// Act
		DeviceUnsupportedException refusal = Assert.IsType<DeviceUnsupportedException>(CommandPolicyEnforcer.Check([policy], operation, "enable secret hunter2-4711"));

		// Assert
		Assert.Equal("read-only.write", operation.DenialReasonCode);
		Assert.Equal(RefusalText("read-only.write"), refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.DoesNotContain("hunter2", refusal.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a denial is classified as unsupported by the failure table.
	/// </summary>
	[Fact]
	public void Check_WhenThePolicyDenies_TheRefusalIsClassifiedAsUnsupported()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny() };

		// Act
		DeviceUnsupportedException refusal = Assert.IsType<DeviceUnsupportedException>(CommandPolicyEnforcer.Check([policy], PolicyContexts.OperationFor(DeviceOperationKind.SendCommands), ["a", "b"]));
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(refusal);

		// Assert
		Assert.True(diagnostic.IsClassified);
		Assert.Equal(NetTillerFailureKind.Unsupported, diagnostic.FailureKind);
	}

	/// <summary>
	/// Verifies that all policies must allow, that they are asked in registration order, and that the first denial wins and stops the chain.
	/// </summary>
	[Fact]
	public void Check_WithSeveralPolicies_AllMustAllow_InOrder_AndTheFirstDenialWins()
	{
		// Arrange
		EventLog log = new();
		RecordingCommandPolicy first = new() { Log = log, Name = "first" };
		RecordingCommandPolicy second = new() { Log = log, Name = "second", Decision = CommandPolicyDecision.Deny("second.no") };
		RecordingCommandPolicy third = new() { Log = log, Name = "third", Decision = CommandPolicyDecision.Deny("third.no") };

		// Act
		DeviceUnsupportedException refusal = Assert.IsType<DeviceUnsupportedException>(CommandPolicyEnforcer.Check([first, second, third], PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), "x"));
		DeviceUnsupportedException? allowed = CommandPolicyEnforcer.Check([first, new RecordingCommandPolicy { Log = log, Name = "other" }], PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), "x");

		// Assert
		Assert.Null(allowed);
		Assert.Equal(RefusalText("second.no"), refusal.Message);
		Assert.Equal(["first", "second", "first", "other"], log.Events);
		Assert.Empty(third.Evaluations);
	}

	/// <summary>
	/// Verifies that a policy that throws denies with the code <c>policy.failed</c>, that what it threw (which may quote the command) is neither in the message nor chained, and that the chain stops.
	/// </summary>
	[Fact]
	public void Check_WhenThePolicyThrows_DeniesWithTheFailedCode_AndDoesNotRepeatWhatItThrew()
	{
		// Arrange
		RecordingCommandPolicy throwing = new() { Throws = new InvalidOperationException("cannot judge 'enable secret hunter2-4711'") };
		RecordingCommandPolicy next = new();

		// Act
		DeviceUnsupportedException refusal = Assert.IsType<DeviceUnsupportedException>(CommandPolicyEnforcer.Check([throwing, next], PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), "enable secret hunter2-4711"));

		// Assert
		Assert.Equal(RefusalText("policy.failed"), refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.DoesNotContain("hunter2", refusal.ToString(), StringComparison.Ordinal);
		Assert.Empty(next.Evaluations);
	}

	/// <summary>
	/// Verifies that a fatal <see cref="OutOfMemoryException"/> from a policy is not taken for a failure of the policy: it is not caught.
	/// </summary>
	[Fact]
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The test proves that the fatal exception is not caught.")]
	public void Check_WhenThePolicyRunsOutOfMemory_DoesNotCatchIt()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Throws = new OutOfMemoryException() };

		// Act and Assert
		_ = Assert.Throws<OutOfMemoryException>(() => CommandPolicyEnforcer.Check([policy], PolicyContexts.OperationFor(DeviceOperationKind.SendCommand), "a"));
	}

	/// <summary>
	/// Verifies that a policy that answers with no decision at all denies with the code <c>policy.failed</c>.
	/// </summary>
	[Fact]
	public void Check_WhenThePolicyAnswersNull_DeniesWithTheFailedCode()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = null };

		// Act
		DeviceUnsupportedException refusal = Assert.IsType<DeviceUnsupportedException>(CommandPolicyEnforcer.Check([policy], PolicyContexts.OperationFor(DeviceOperationKind.SendCommands), ["a"]));

		// Assert
		Assert.Equal(RefusalText("policy.failed"), refusal.Message);
	}

	/// <summary>
	/// Verifies that a policy is given a <see cref="PolicyContext"/> that describes the call: the kind, the device type, the host, the port, the identity, the credential domain, the transport and the number of commands.
	/// </summary>
	[Fact]
	public void Check_GivesThePolicyTheContextOfTheCall()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		DeviceOperationContext operation = new(DeviceOperationKind.SendConfig, "r1.example.com", 2222, "cisco_ios", "inventory-r1", deviceKey: "inventory-r1", credentialDomain: "lab", transportName: TestProtocols.SSH, commandCount: 2);

		// Act
		DeviceUnsupportedException? refusal = CommandPolicyEnforcer.Check([policy], operation, ["interface Loopback1", "shutdown"]);

		// Assert
		Assert.Null(refusal);
		PolicyContext context = Assert.Single(policy.Contexts);
		Assert.Equal(DeviceOperationKind.SendConfig, context.Kind);
		Assert.Equal("cisco_ios", context.DeviceType);
		Assert.Equal("r1.example.com", context.Host);
		Assert.Equal(2222, context.Port);
		Assert.Equal("inventory-r1", context.Identity);
		Assert.Equal("inventory-r1", context.DeviceKey);
		Assert.Equal("lab", context.CredentialDomain);
		Assert.Equal("ssh", context.TransportName);
		Assert.Equal(2, context.CommandCount);
	}

	/// <summary>
	/// Verifies that every policy of the chain is given the same context, and that the form of the call for one command gives it too.
	/// </summary>
	[Fact]
	public void Check_GivesEveryPolicyOfTheChainTheSameContext()
	{
		// Arrange
		RecordingCommandPolicy first = new();
		RecordingCommandPolicy second = new();

		// Act
		DeviceUnsupportedException? refusal = CommandPolicyEnforcer.Check([first, second], PolicyContexts.OperationFor(DeviceOperationKind.SendCommand, credentialDomain: "lab"), "show version");

		// Assert
		Assert.Null(refusal);
		PolicyContext seenByFirst = Assert.Single(first.Contexts);
		PolicyContext seenBySecond = Assert.Single(second.Contexts);
		Assert.Same(seenByFirst, seenBySecond);
		Assert.Equal("lab", seenByFirst.CredentialDomain);
	}
}
