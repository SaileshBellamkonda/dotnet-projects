// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Class fixture that starts one <see cref="WorkflowIntegrationHost"/> whose <c>linux</c> deny list holds <c>ip link set</c>, the command that the Linux platform bounces a port with.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class DenyingKernelPortDownFixture(NetTillerPostgreSqlFixture postgres) : PostgreSqlHostFixture(postgres)
{
	/// <inheritdoc/>
	internal override WorkflowHostOptions? HostOptions { get; } = GovernedKernelOptions.For("ip link set");
}
