// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Class fixture that starts one <see cref="WorkflowIntegrationHost"/> whose <c>linux</c> deny list holds an entry that no line of the product matches: the gate is registered and asked, and lets every line through.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class UnrelatedListKernelPortDownFixture(NetTillerPostgreSqlFixture postgres) : PostgreSqlHostFixture(postgres)
{
	/// <inheritdoc/>
	internal override WorkflowHostOptions? HostOptions { get; } = GovernedKernelOptions.For("nt-it-unrelated-entry");
}
