// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The endpoint contract for RESTCONF. The scenarios that do not apply are skipped with their reason and are
/// pinned by <see cref="RestConfHarnessCapabilityTests"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The base class disposes the harness of each scenario.")]
public sealed class RestConfEndpointContractTests : EndpointContractTests
{
	protected override ValueTask<IEndpointContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IEndpointContractHarness>(new RestConfContractHarness());
}
