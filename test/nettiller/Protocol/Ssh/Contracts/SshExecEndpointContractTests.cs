// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests run the experimental endpoint contract

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The endpoint contract on the operation runner, for a line protocol carried on exec channels of an SSH connection without a shell.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The base class disposes the harness of each scenario.")]
public sealed class SshExecEndpointContractTests : EndpointContractTests
{
	protected override async ValueTask<IEndpointContractHarness> CreateHarnessAsync() => await SshExecEndpointContractHarness.CreateAsync(cancellationToken: TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that the endpoint that runs here over SSH names no type of the SSH package.
	/// </summary>
	[Fact]
	public void Endpoint_NamesNoTypeOfTheSshPackage() => SshFreeSources.Assert("test/nettiller/TestKit/TestDoubles/LineChannelEndpoint.cs");
}
