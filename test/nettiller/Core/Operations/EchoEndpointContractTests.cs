// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests run the experimental endpoint contract

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The endpoint contract on the operation runner, for a line protocol carried on in-memory channels.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The base class disposes the harness of each scenario.")]
public sealed class EchoEndpointContractTests : EndpointContractTests
{
	protected override ValueTask<IEndpointContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IEndpointContractHarness>(EchoEndpointContractHarness.Create());

	/// <summary>
	/// Verifies that the adapter runs every scenario of the contract, and nothing else, so that a protocol which derives from it leaves none out.
	/// </summary>
	[Fact]
	public void Adapter_HasOneFactForEveryScenario()
	{
		IEnumerable<string> facts = typeof(EndpointContractTests).GetMethods()
			.Where(static method => method.IsVirtual && method.IsDefined(typeof(FactAttribute), inherit: false))
			.Select(static method => method.Name);

		Assert.Equal(EndpointContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal), facts.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the harness and the endpoint name no type of the SSH package: the contract holds for a channel of any carrier.
	/// </summary>
	[Fact]
	public void HarnessAndEndpoint_NameNoTypeOfTheSshPackage() => SshFreeSources.Assert(
		"test/nettiller/Core/Operations/EchoEndpointContractHarness.cs",
		"test/nettiller/TestKit/TestDoubles/LineChannelEndpoint.cs",
		"test/nettiller/TestKit/TestDoubles/LineEchoDevice.cs",
		"test/nettiller/TestKit/Adapters/LineEndpointContractHarness.cs");
}
