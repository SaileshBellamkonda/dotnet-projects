// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The session write gate contract, run against one gate that is registered with the governance verb and handed to the sessions by the container as it is.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class RegisteredSessionWriteGateContractTests : SessionWriteGateContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ISessionWriteGateContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ISessionWriteGateContractHarness>(SessionWriteGateContractHarness.OneGate());
}

/// <summary>
/// The session write gate contract, run against two registered gates that split the deny list between them: the container composes them, so the gate that the sessions get is the composition, and it must keep the contract as one gate does.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class ComposedSessionWriteGateContractTests : SessionWriteGateContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ISessionWriteGateContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ISessionWriteGateContractHarness>(SessionWriteGateContractHarness.TwoGates());
}

/// <summary>
/// The session write gate contract, run against two registered gates of which the first allows everything: the composition denies what the second denies, because all gates must allow.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class AllowingFirstSessionWriteGateContractTests : SessionWriteGateContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ISessionWriteGateContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ISessionWriteGateContractHarness>(SessionWriteGateContractHarness.AllowingGateFirst());
}
