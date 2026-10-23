// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The connection guard contract, run against <see cref="ReferenceConnectionGuard"/> as a rate limit: the guard refuses a device whose attempts are used up as busy.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class RateLimitedConnectionGuardContractTests : ConnectionGuardContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<IConnectionGuardContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IConnectionGuardContractHarness>(ConnectionGuardContractHarness.RateLimited());
}

/// <summary>
/// The connection guard contract, run against <see cref="ReferenceConnectionGuard"/> as a lockout guard: the guard refuses a device that refused the credentials too often as locked out.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class LockingOutConnectionGuardContractTests : ConnectionGuardContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<IConnectionGuardContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IConnectionGuardContractHarness>(ConnectionGuardContractHarness.LockingOut());
}
