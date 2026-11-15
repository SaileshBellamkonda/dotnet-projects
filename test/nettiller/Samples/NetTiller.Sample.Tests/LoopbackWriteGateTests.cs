// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The decisions of the session write gate of the sample, asked directly the way a session asks: which texts of which kinds it refuses, which it lets through, and what a refusal says.
/// </summary>
public sealed class LoopbackWriteGateTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static WriteGateRequest Request(params IReadOnlyList<GatedWrite> writes) => new() { Writes = writes, DeviceType = SampleNames.DEVICE_TYPE };

	private static GatedWrite Write(WriteKind kind, string text) => new() { Kind = kind, Text = text };

	[Theory]
	[InlineData(WriteKind.Command, "reload")]
	[InlineData(WriteKind.Command, "RELOAD in 5")]
	[InlineData(WriteKind.Command, "erase startup-config")]
	[InlineData(WriteKind.Command, "write erase")]
	[InlineData(WriteKind.Command, "WRITE   ERASE")]
	[InlineData(WriteKind.Command, "format flash:")]
	[InlineData(WriteKind.Command, "delete /force flash:config.text")]
	[InlineData(WriteKind.Command, "  reload  ")]
	[InlineData(WriteKind.ConfigLine, "erase flash:")]
	[InlineData(WriteKind.ConfigModeCommand, "format")]
	[InlineData(WriteKind.Raw, "reload\r\n")]
	[InlineData(WriteKind.Raw, "show clock\r\nerase startup-config\r\n")]
	[InlineData(WriteKind.Raw, "\r\n\r\n  write erase\r\n")]
	public async Task EvaluateAsync_WithADangerousWrite_Denies_WithTheFixedReasonCodeOnly(WriteKind kind, string text)
	{
		LoopbackWriteGate gate = new();

		CommandPolicyDecision decision = await gate.EvaluateAsync(Request(Write(kind, text)), Ct);

		Assert.False(decision.Allowed);
		Assert.Equal(LoopbackWriteGate.DENIED_CODE, decision.ReasonCode);
	}

	[Theory]
	[InlineData(WriteKind.Command, "show clock")]
	[InlineData(WriteKind.Command, "show reload-reason")]
	[InlineData(WriteKind.Command, "show erase-log")]
	[InlineData(WriteKind.Command, "write memory")]
	[InlineData(WriteKind.Command, "wr")]
	[InlineData(WriteKind.Command, "formatted")]
	[InlineData(WriteKind.Command, "erased")]
	[InlineData(WriteKind.Command, "")]
	[InlineData(WriteKind.Command, "   ")]
	[InlineData(WriteKind.ConfigLine, "description reload of the uplink")]
	[InlineData(WriteKind.Commit, "")]
	[InlineData(WriteKind.Save, "")]
	[InlineData(WriteKind.Raw, "show clock\r\nshow version\r\n")]
	public async Task EvaluateAsync_WithASafeWrite_Allows(WriteKind kind, string text)
	{
		LoopbackWriteGate gate = new();

		CommandPolicyDecision decision = await gate.EvaluateAsync(Request(Write(kind, text)), Ct);

		Assert.True(decision.Allowed);
	}

	[Fact]
	public async Task EvaluateAsync_WithADangerousWriteAmongSafeOnes_Denies()
	{
		LoopbackWriteGate gate = new();

		CommandPolicyDecision decision = await gate.EvaluateAsync(
			Request(Write(WriteKind.ConfigLine, "interface Loopback0"), Write(WriteKind.ConfigLine, "delete flash:old.cfg"), Write(WriteKind.Commit, string.Empty)),
			Ct);

		Assert.False(decision.Allowed);
		Assert.Equal(LoopbackWriteGate.DENIED_CODE, decision.ReasonCode);
	}

	[Fact]
	public async Task EvaluateAsync_WithOnlySafeWrites_Allows_AndTheDecisionNeedsNoOperation()
	{
		LoopbackWriteGate gate = new();

		CommandPolicyDecision decision = await gate.EvaluateAsync(Request(Write(WriteKind.Command, "show clock"), Write(WriteKind.Command, "show version")), Ct);

		Assert.True(decision.Allowed);
		Assert.Equal(CommandPolicyDecision.ALLOWED_CODE, decision.ReasonCode);
	}

	[Fact]
	public async Task EvaluateAsync_WithANullRequest_Throws()
	{
		LoopbackWriteGate gate = new();

		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await gate.EvaluateAsync(null!, Ct));
	}

	[Fact]
	public void DeniedCode_IsAValidReasonCode() =>
		Assert.Equal(LoopbackWriteGate.DENIED_CODE, CommandPolicyDecision.Deny(LoopbackWriteGate.DENIED_CODE).ReasonCode);
}
