// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// What a <see cref="WorkflowIntegrationHost"/> is built from. The defaults are what most tests want; a test changes only what it is about.
/// </summary>
internal sealed record WorkflowHostOptions
{
	/// <summary>
	/// Gets how long the store keeps a claimed workflow or step work item locked; <see langword="null"/> for the provider default (two minutes). A worker that dies
	/// (or is stopped: the release of the instance it holds is a call that its own shutdown cancels) leaves the instance locked in storage until this expires, so a new worker
	/// resumes it only then. The restart tests shorten it. Keep it well above the longest step of the test: the storage lets a step's lock run out at the same setting (a five
	/// second lock made a nine second step run twice and corrupted the history of its workflow).
	/// </summary>
	public TimeSpan? LeaseDuration { get; init; }

	/// <summary>Gets the credential domains of the worker.</summary>
	public IReadOnlyList<WorkflowDomain> Domains { get; init; } = WorkflowDomain.Defaults;

	/// <summary>Gets the command the <c>linux</c> driver runs to read the configuration (the driver has no built-in one); <see langword="null"/> leaves the driver without one.</summary>
	public string? LinuxRunningConfigCommand { get; init; } = "cat /etc/app.conf";

	/// <summary>
	/// Gets the step timeout every credential domain is registered with, before <see cref="ConfigureSteps"/> runs. A host that talks to a real device raises it above the
	/// 120 second commit read timeout of the config steps, or a cut-off commit would end as <c>CommitOutcomeUnknown</c> instead of its real result.
	/// </summary>
	public TimeSpan StepTimeout { get; init; } = TimeSpan.FromSeconds(60);

	/// <summary>
	/// Gets the longest <see cref="WorkflowIntegrationHost.RunAsync{TInput, TResult}"/> waits for a workflow; <see langword="null"/> for
	/// <see cref="WorkflowIntegrationHost.WorkflowDeadline"/>. A host with a raised <see cref="StepTimeout"/> keeps this above it, so a cut-off step surfaces as a failed workflow and not as the host's own timeout.
	/// </summary>
	public TimeSpan? RunDeadline { get; init; }

	/// <summary>
	/// Gets test-only workflow types (classes annotated with <c>[Workflow]</c>) that the worker registers next to the real NetTiller ones, for example one that schedules a step by itself
	/// because no product workflow does, or a parent that schedules the real ones by name.
	/// </summary>
	public IReadOnlyList<Type> ExtraWorkflows { get; init; } = [];

	/// <summary>
	/// Gets the texts whose presence in a finished run's history, input, output or status fails the run's secrecy scan next to the domains' credentials, or <see langword="null"/> for
	/// <see cref="SecretScan.PrivateKeyMarkers"/>. A tier that runs against real network operating systems narrows it to the marker that only private-key material carries: their configurations
	/// legitimately hold <c>-----BEGIN CERTIFICATE-----</c> blocks.
	/// </summary>
	public IReadOnlyList<string>? PrivateKeyMarkers { get; init; }

	/// <summary>Gets a hook that changes the Core options of a domain after the defaults (the argument is the domain key, <see langword="null"/> for the default domain).</summary>
	public Action<string?, NetTillerOptions>? ConfigureCore { get; init; }

	/// <summary>
	/// Gets a hook that changes the SSH options of a domain after the defaults (the argument is the domain key, <see langword="null"/> for the default domain): the pins of a real server, whose host key is
	/// pinned under its own <c>host:port</c> and not under the loopback address of the scripted servers.
	/// </summary>
	public Action<string?, SshOptions>? ConfigureSsh { get; init; }

	/// <summary>Gets a hook that configures the NetTiller builder of an SSH domain after its protocol was selected (the first argument is the domain key): what a device needs from the SSH client.</summary>
	public Action<string?, INetTillerBuilder>? ConfigureSshDomain { get; init; }

	/// <summary>
	/// Gets whether the worker also registers the credential domain <see cref="WorkflowDomain.TELNET"/>, which selects Telnet as its session protocol. A credential domain has one session protocol, so Telnet cannot
	/// join the SSH domains. The protocol is switched off unless <see cref="ConfigureTelnet"/> allows it, so a request that names the domain with a Telnet device type is refused by the package itself
	/// ("Telnet is disabled"); without the domain, a Telnet device type is refused because the transport is not there.
	/// </summary>
	public bool AddTelnetDomain { get; init; }

	/// <summary>Gets a hook that changes the Telnet options of the Telnet domain after the defaults (the argument is the key of that domain); it is used only when <see cref="AddTelnetDomain"/> is set.</summary>
	public Action<string?, TelnetOptions>? ConfigureTelnet { get; init; }

	/// <summary>Gets a hook that changes the step options of a domain after the defaults (the argument is the domain key, <see langword="null"/> for the default domain).</summary>
	public Action<string?, NetTillerStepOptions>? ConfigureSteps { get; init; }

	/// <summary>
	/// Gets a hook that changes the service collection of the worker after the NetTiller services of every domain are registered and before the host is built: a lab test wraps the session factory of a router that
	/// throttles logins in it.
	/// </summary>
	public Action<IServiceCollection>? ConfigureServices { get; init; }

	/// <summary>Gets whether the worker starts together with the host (<see langword="true"/>) or only when the test starts it.</summary>
	public bool StartWorker { get; init; } = true;
}
