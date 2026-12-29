// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>Sets a server up again, in a container of its own.</summary>
/// <remarks>
/// <para>
/// What outlasts a reload comes from the host: the clock, the logger factory, the redactor of logs and the audit
/// recorder, so that the audit trail goes on with its numbers.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshServerReconfiguration(IServiceProvider host, string? name, Action<ISshServerBuilder>? reconfigure)
{
	public ServiceProvider Build()
	{
		if (reconfigure is null)
		{
			throw new InvalidOperationException($"{nameof(SshServerAdministrationOptions.Reconfigure)} is not set, so there is nothing to read.");
		}

		ServiceCollection services = new();
		Keep(services, host.GetService<TimeProvider>());
		Keep(services, host.GetService<ILoggerFactory>());
		Keep(services, host.GetService<IRedactorProvider>());

		if (host.GetSshAuditRecorder(name) is { } recorder)
		{
			_ = name is null ? services.AddSingleton(recorder) : services.AddKeyedSingleton(name, recorder);
		}

		reconfigure(services.AddSshServer(name));

		return services.BuildServiceProvider();
	}

	// An instance that is registered is not disposed with the container.
	private static void Keep<T>(ServiceCollection services, T? service)
		where T : class
	{
		if (service is not null)
		{
			_ = services.AddSingleton(service);
		}
	}
}
