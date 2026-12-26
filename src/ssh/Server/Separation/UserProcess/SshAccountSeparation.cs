// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>Turns separation on for a server that has operating system accounts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshAccountSeparation(IServiceProvider services) : IPostConfigureOptions<SshServerSeparationOptions>
{
	public void PostConfigure(string? name, SshServerSeparationOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		bool accounts = string.IsNullOrEmpty(name)
			? services.GetServices<ISshAccountProvider>().Any()
			: services.GetKeyedServices<ISshAccountProvider>(name).Any();

		if (accounts)
		{
			options.Enabled = true;
		}
	}
}
