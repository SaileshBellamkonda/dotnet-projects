// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>Refuses a server whose administration cannot work: settings out of range, or a transport without a principal.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshAdministrationValidation(IServiceProvider services, string? serverName) : IValidateOptions<SshServerAdministrationOptions>
{
	public ValidateOptionsResult Validate(string? name, SshServerAdministrationOptions options)
	{
		if (name != (serverName ?? Options.DefaultName))
		{
			return ValidateOptionsResult.Skip;
		}

		List<string> failures =
		[
			.. SshAdministrationService.Transports(services, serverName)
				.Where(static transport => !transport.SuppliesPrincipal)
				.Select(static transport => $"The administration transport '{transport.Name}' supplies no principal, so it would let anybody in."),
		];

		// A timer takes up to this many milliseconds.
		if (options.DrainTimeout < TimeSpan.Zero || options.DrainTimeout.TotalMilliseconds > uint.MaxValue - 1 || options.WatcherBufferSize < 1 || options.MaximumWatches < 1 || options.WatchNotice is null)
		{
			failures.Add("The drain time is from nothing to 49 days, the watcher buffer and the number of watches are at least 1 and the notice is set.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}

/// <summary>Starts and stops the administration transports of one server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshAdministrationService(IServiceProvider services, string? name) : IHostedService
{
	private readonly List<ISshAdministrationTransport> _started = [];

	public static IEnumerable<ISshAdministrationTransport> Transports(IServiceProvider services, string? name) =>
		name is null ? services.GetServices<ISshAdministrationTransport>() : services.GetKeyedServices<ISshAdministrationTransport>(name);

	public async Task StartAsync(CancellationToken cancellationToken)
	{
		// Validates, also where no host did it before.
		_ = services.GetRequiredService<IOptionsMonitor<SshServerAdministrationOptions>>().Get(name ?? Options.DefaultName);
		ISshServerAdministration administration = name is null
			? services.GetRequiredService<ISshServerAdministration>()
			: services.GetRequiredKeyedService<ISshServerAdministration>(name);

		foreach (ISshAdministrationTransport transport in Transports(services, name))
		{
			await transport.StartAsync(administration, cancellationToken).ConfigureAwait(false);
			_started.Add(transport);
		}
	}

	public async Task StopAsync(CancellationToken cancellationToken)
	{
		foreach (ISshAdministrationTransport transport in _started)
		{
			await transport.StopAsync(cancellationToken).ConfigureAwait(false);
		}

		_started.Clear();
	}
}
