// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.Web.NetTiller;

/// <summary>
/// Entry point of the standalone NetTiller sample: ASP.NET Core and plain dependency injection, no workflow engine.
/// </summary>
internal sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
		IServiceCollection services = builder.Services;

		// The default credential domain, bound to the "NetTiller" section, with the SSH transport (host key pins live in "NetTiller:Ssh"), the bundled template collection for parsing, and the NetTiller health checks.
		INetTillerBuilder defaultDomain = services.AddNetTiller("NetTiller", validateOptionsOnStart: true).ConfigureDrivers(static drivers => drivers.AddDefaultDrivers()).UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true).UseTextExtractTemplates(static templates => templates.AddDefaultTemplates()).ConfigureObservability(static observability => observability.AddHealthChecks());

		// A second credential domain: options name == service key == "lab", resolved with [FromKeyedServices("lab")]. It has its own SSH options, so its own pins,
		// and its own health check.
		services.AddNetTiller("NetTiller:Lab", serviceKey: DeviceInventory.LAB_DOMAIN, validateOptionsOnStart: true).UseSshProtocol("NetTiller:Lab:Ssh", validateOptionsOnStart: true).ConfigureObservability(static observability => observability.AddHealthChecks());

		services.AddOptions<SampleOptions>().BindConfiguration(SampleOptions.SECTION_NAME).ValidateOnStart();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SampleOptions>, SampleOptionsValidator>());

		services.AddSingleton<DeviceInventory>();
		services.AddSingleton<ConfigSnapshotService>();
		services.AddSingleton<ConfigSnapshotStore>();
		services.AddHostedService<NightlyBackupService>();

		// NetTiller cannot add itself to the host's health check service: add the registrations of the checks, one set for the process and one check per credential domain (null is the default domain).
		IHealthChecksBuilder checks = services.AddHealthChecks();
		foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations([null, DeviceInventory.LAB_DOMAIN]))
		{
			checks.Add(registration);
		}

		// RESTCONF is off unless Sample:RestConf:Enabled is set: then it joins the default credential domain, with its options in "NetTiller:RestConf" (pins and trust),
		// and the write gate of the sample. Nothing of it is registered otherwise.
		bool restConf = builder.Configuration.GetValue<bool>($"{SampleOptions.SECTION_NAME}:RestConf:Enabled");
		if (restConf)
		{
			_ = defaultDomain.UseRestConfProtocol("NetTiller:RestConf", validateOptionsOnStart: true).ConfigureGovernance(static governance => governance.AddSessionWriteGate<RestConfWriteGate>());
		}

		// NETCONF over TLS is off unless Sample:NetConf:Enabled is set, in the same way: options in "NetTiller:NetConf", and the approval and write policy of the sample.
		bool netConf = builder.Configuration.GetValue<bool>($"{SampleOptions.SECTION_NAME}:NetConf:Enabled");
		if (netConf)
		{
			_ = defaultDomain.UseNetConfProtocol("NetTiller:NetConf", validateOptionsOnStart: true).ConfigureGovernance(static governance => governance.AddApprovalHook<NetConfChangeControl>().AddSessionWriteGate<NetConfChangeControl>());
		}

		WebApplication app = builder.Build();

		// /health runs every registered check. Liveness runs the tagged engine check only (is the engine able to run an operation), readiness runs the rest.
		app.MapHealthChecks("/health");
		app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = registration => registration.Tags.Contains(NetTillerHealthChecks.LIVE_TAG) });
		app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = registration => registration.Tags.Contains(NetTillerHealthChecks.READY_TAG) });
		app.MapDeviceEndpoints();
		if (restConf)
		{
			_ = app.MapRestConfEndpoints();
		}

		if (netConf)
		{
			_ = app.MapNetConfEndpoints();
		}

		await app.RunAsync().ConfigureAwait(false);
	}
}
