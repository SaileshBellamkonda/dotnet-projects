// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Class fixture that starts one <see cref="WorkflowIntegrationHost"/> for a test class of the kernel-backed PortDown suite, like <see cref="PortDownFixture"/>, with the
/// read timeouts of the client raised to thirty seconds (<see cref="NetTillerOptions.ReadTimeout"/> from ten, <see cref="NetTillerOptions.ConfigReadTimeout"/> from fifteen).
/// </summary>
/// <remarks>
/// The simulated vendor CLI answers a status read, a configuration line (the <c>shutdown</c> of an IOS-like platform) or a commit by running a command in a node of the lab, and a command takes a fraction
/// of a second on a quiet box. Measured with every class of the suite running at once, on a machine that was also busy with other work, a command took a median of 0.3 to 0.7 seconds and, in the worst
/// of three measured runs, up to eight seconds. The client's timeouts must stay clear of that: a command that is slow because the machine is loaded must not read as a device that stopped answering.
/// Both timeouts matter, because the writes to the kernel happen in the reply to a configuration line or a commit, which <see cref="NetTillerOptions.ConfigReadTimeout"/> bounds. The interface state gives
/// a command less time (<see cref="ContainerLabInterfaceState"/>, twenty-five seconds) than either, so a command that really hangs is reported as the lab's failure, with the command named, before the
/// client gives up on the device. (The figures were taken with a temporary instrumentation of the lab's command runner, which is not kept.)
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class KernelPortDownFixture(NetTillerPostgreSqlFixture postgres) : PostgreSqlHostFixture(postgres)
{
	private static readonly TimeSpan _readTimeout = TimeSpan.FromSeconds(30);

	/// <inheritdoc/>
	internal override WorkflowHostOptions? HostOptions { get; } = new()
	{
		ConfigureCore = static (_, core) =>
		{
			core.ReadTimeout = _readTimeout;
			core.ConfigReadTimeout = _readTimeout;
		},
	};
}
