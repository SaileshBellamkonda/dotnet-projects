// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;
using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The session write gate contract suite of NetTiller.TestKit, run against the write gate that the engine registers, in real sessions: the engine passes the same suite as the gate of the core. The engine has no dependency that could fail or hang and sets no
/// time bound, so the scenarios about those are not applicable and are skipped with the reason.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class PolicyEngineWriteGateContractTests : SessionWriteGateContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ISessionWriteGateContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ISessionWriteGateContractHarness>(new EngineGateHarness());

	private sealed class EngineGateHarness : ISessionWriteGateContractHarness
	{
		public SessionWriteGateContractCapabilities Capabilities { get; } = new() { DecidesPerWrite = true, CanFail = false };

		public ISessionWriteGate Gate { get; } = new PolicyEngineWriteGate(SetOf(Rule(PolicyEffect.Deny, commands: ["^write erase", "^delete ", "^erase ", "^format$"])));

		public IReadOnlyList<GatedWrite> Allowed { get; } =
		[
			new() { Kind = WriteKind.Command, Text = "show clock" },
			new() { Kind = WriteKind.ConfigLine, Text = "hostname lab1" },
			new() { Kind = WriteKind.ConfigLine, Text = "description uplink" },
			new() { Kind = WriteKind.Raw, Text = "show version\n" },
			new() { Kind = WriteKind.ConfigModeCommand, Text = "configure terminal" },
			new() { Kind = WriteKind.Save, Text = string.Empty },
		];

		public IReadOnlyList<GatedWrite> Denied { get; } =
		[
			new() { Kind = WriteKind.Command, Text = "write erase" },
			new() { Kind = WriteKind.ConfigLine, Text = "delete flash:old.cfg" },
			new() { Kind = WriteKind.Raw, Text = "erase startup-config\n" },
			new() { Kind = WriteKind.ConfigModeCommand, Text = "format" },
		];

		public ValueTask<ISessionWriteGate> CreateGateWithFailingDependencyAsync(CancellationToken cancellationToken) =>
			throw new NotSupportedException("The gate of the engine has no dependency that could fail; the harness says so with CanFail.");

		public ValueTask<ISessionWriteGate> CreateGateWithHangingDependencyAsync(CancellationToken cancellationToken) =>
			throw new NotSupportedException("The gate of the engine has no dependency that could hang; the harness says so by setting no CallBound.");

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
