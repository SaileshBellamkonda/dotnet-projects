// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the harness drives the experimental operation runner

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The endpoint contract with the circuit breaker and the lockout guard of this package.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The base class disposes the harness of each scenario.")]
public sealed class ResilienceEndpointContractTests : EndpointContractTests
{
	protected override ValueTask<IEndpointContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IEndpointContractHarness>(new Harness());

	private sealed class Harness : MemoryLineEndpointContractHarness
	{
		public override IDeviceOperationRunner? RunnerWithResilience =>
			field ??= BuildRunner(static builder => builder.ConfigureGovernance(static governance => governance.AddCircuitBreaker().AddLockoutGuard()));
	}
}
