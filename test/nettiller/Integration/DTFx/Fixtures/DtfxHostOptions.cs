// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// What a <see cref="DtfxHost"/> is built from. The defaults are what most tests want; a test changes only what it is about.
/// </summary>
internal sealed record DtfxHostOptions
{
	/// <summary>Gets the connection string of a PostgreSQL database for the durable storage, or <see langword="null"/> for the EF Core in-memory database.</summary>
	public string? PostgresConnectionString { get; init; }

	/// <summary>
	/// Gets how long the server keeps an orchestration work item and an activity work item locked; <see langword="null"/> for the library default (a minute). A worker that dies
	/// (or is stopped: the release of the instance it holds is a call that its own shutdown cancels) leaves the instance locked in storage until this expires, so a new worker
	/// resumes it only then: 55 seconds after the restart with the default, measured. The restart tests shorten it. Keep it well above the longest activity of the test: the
	/// storage lets an activity's lock run out at the same setting (a five second lock made a nine second activity run twice and corrupted the history of its orchestration).
	/// </summary>
	public TimeSpan? WorkItemLockTimeout { get; init; }

	/// <summary>Gets the credential domains of the worker.</summary>
	public IReadOnlyList<DtfxDomain> Domains { get; init; } = DtfxDomain.Defaults;

	/// <summary>Gets the command the <c>linux</c> driver runs to read the configuration (the driver has no built-in one).</summary>
	public string LinuxRunningConfigCommand { get; init; } = "cat /etc/app.conf";

	/// <summary>Gets a hook that changes the Core options of a domain after the defaults (the argument is the domain key, <see langword="null"/> for the default domain).</summary>
	public Action<string?, NetTillerOptions>? ConfigureCore { get; init; }

	/// <summary>
	/// Gets a hook that changes the SSH options of a domain after the defaults (the argument is the domain key, <see langword="null"/> for the default domain): the pins of a real server, whose host key is
	/// pinned under its own <c>host:port</c> and not under the loopback address of the scripted servers.
	/// </summary>
	public Action<string?, SshOptions>? ConfigureSsh { get; init; }

	/// <summary>
	/// Gets whether the worker also registers the credential domain <see cref="DtfxDomain.TELNET"/>, which selects Telnet as its session protocol. A credential domain has one session protocol, so Telnet cannot
	/// join the SSH domains. The protocol is switched off unless <see cref="ConfigureTelnet"/> allows it, so a request that names the domain with a Telnet device type is refused by the package itself
	/// ("Telnet is disabled"); without the domain, a Telnet device type is refused because the transport is not there.
	/// </summary>
	public bool AddTelnetDomain { get; init; }

	/// <summary>Gets a hook that changes the Telnet options of the Telnet domain after the defaults (the argument is the key of that domain); it is used only when <see cref="AddTelnetDomain"/> is set.</summary>
	public Action<string?, TelnetOptions>? ConfigureTelnet { get; init; }

	/// <summary>Gets a hook that changes the activity options of a domain after the defaults (the argument is the domain key, <see langword="null"/> for the default domain).</summary>
	public Action<string?, NetTillerActivityOptions>? ConfigureActivities { get; init; }

	/// <summary>
	/// Gets a hook that changes the service collection of the worker after the NetTiller services of every domain are registered and before the host is built: a test registers the governance of the worker in it.
	/// </summary>
	public Action<IServiceCollection>? ConfigureServices { get; init; }

	/// <summary>Gets whether the worker starts together with the host (<see langword="true"/>) or only when the test starts it.</summary>
	public bool StartWorker { get; init; } = true;

	/// <summary>
	/// Gets test-only orchestration types (classes annotated with <c>[Orchestration]</c>) that the worker registers next to the real NetTiller ones, for example one that schedules an activity by itself
	/// because no product orchestration does.
	/// </summary>
	public IReadOnlyList<Type> ExtraOrchestrations { get; init; } = [];
}
