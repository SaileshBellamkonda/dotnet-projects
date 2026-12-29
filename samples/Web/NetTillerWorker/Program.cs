// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTillerWorker;

/// <summary>
/// Entry point of the NetTiller workflow worker sample: a Workflow worker that hosts the NetTiller device steps and the
/// nine workflows, plus an optional hosted driver that starts workflows for demonstration.
/// </summary>
internal static class Program
{
	/// <summary>The service key of the second credential domain: options name == service key == "lab".</summary>
	private const string LAB_DOMAIN = "lab";

	/// <summary>The command that reads the configuration of a Linux host, unless <c>Sample:LinuxRunningConfigCommand</c> names another.</summary>
	private const string DEFAULT_LINUX_RUNNING_CONFIG_COMMAND = "cat /etc/ssh/sshd_config";

	/// <summary>How much longer than <see cref="NetTillerStepOptions.StepTimeout"/> the worker waits for an in-flight step before a shutdown gives up on it.</summary>
	private static readonly TimeSpan _gracefulStopTimeout = TimeSpan.FromMinutes(3);

	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		// The content root is the output folder, so appsettings.json and inventory.json are found wherever the sample is started from.
		HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
		{
			Args = args,
			ContentRootPath = AppContext.BaseDirectory,
		});

		IServiceCollection services = builder.Services;

		// Storage: a remote Workflow.Api deployment's store plane over HTTP, exactly like samples/Web/WorkflowWorker.
		WorkflowWorkerHostOptions workflow = builder.Configuration
			.GetSection(WorkflowWorkerHostOptions.SECTION_NAME)
			.Get<WorkflowWorkerHostOptions>() ?? new WorkflowWorkerHostOptions();

		if (workflow.BaseAddress is null || string.IsNullOrWhiteSpace(workflow.HubName) || string.IsNullOrWhiteSpace(workflow.ApiKey))
		{
			throw new InvalidOperationException(
				$"{WorkflowWorkerHostOptions.SECTION_NAME}:BaseAddress, :HubName, and :ApiKey are all required.");
		}

		services.AddHttpWorkflowStore(store =>
		{
			store.BaseAddress = workflow.BaseAddress;
			store.HubName = workflow.HubName;
			store.ApiKey = workflow.ApiKey;
		});
		services.AddWorkflowClient();

		// The linux driver has no "show configuration" command of its own, so the backup scenario (o4) would end Unsupported. Name one. The
		// driver registry is one immutable singleton per service provider that every credential domain shares, so this single registration serves both domains;
		// AddNetTillerSteps below does not hand back its Core builder, so the driver and the SSH transport of each domain are added through separate
		// AddNetTiller calls (registrations of the same key are merged; nothing is bound or duplicated).
		string linuxRunningConfigCommand = builder.Configuration["Sample:LinuxRunningConfigCommand"] is { } configuredCommand && !string.IsNullOrWhiteSpace(configuredCommand)
			? configuredCommand
			: DEFAULT_LINUX_RUNNING_CONFIG_COMMAND;
		services.AddNetTiller(configure: null)
			.ConfigureDrivers(drivers => drivers.AddDefaultDrivers().UpdateLinuxDriver(options => options.RunningConfigCommand = linuxRunningConfigCommand))
			.UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true)
			.UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());

		// The template engine belongs to the whole container: this one call serves both domains, and the steps register no parser of their own.
		// The SSH transport of the second domain: its own options (the host key pins of its devices), bound under the name of the service key.
		services.AddNetTiller(configure: null, serviceKey: LAB_DOMAIN).UseSshProtocol("NetTiller:Lab:Ssh", validateOptionsOnStart: true);

		// RESTCONF is off unless Sample:RestConf:Enabled is set (the switch of samples/Web/NetTiller). Then the default credential domain also selects RESTCONF, with its options in
		// "NetTiller:RestConf" (the pin of the server certificate), and the steps are added. A device that is reached over RESTCONF is named with the device type "endpoint_only" in the request.
		bool restConf = builder.Configuration.GetValue<bool>("Sample:RestConf:Enabled");
		if (restConf)
		{
			_ = services.AddNetTiller(configure: null).UseRestConfProtocol("NetTiller:RestConf", validateOptionsOnStart: true);
		}

		// NETCONF is off unless Sample:NetConf:Enabled is set, in the same way, with its options in "NetTiller:NetConf". The only credential of NETCONF over TLS is a client
		// certificate, which an IDeviceCredentialProvider or Tls.ClientCertificateSelector of the host has to supply; this sample supplies none.
		bool netConf = builder.Configuration.GetValue<bool>("Sample:NetConf:Enabled");
		if (netConf)
		{
			_ = services.AddNetTiller(configure: null).UseNetConfProtocol("NetTiller:NetConf", validateOptionsOnStart: true);
		}

		services.AddWorkflowWorker(
			worker =>
			{
				worker.AddNetTillerWorkflows();

				// Two credential domains, one call each. The section name is the FIRST parameter of this overload, but a single positional string
				// would bind to the other overload as the service key, so the argument is named. Each call binds NetTillerOptions from the section
				// and NetTillerStepOptions from "<section>:Steps", both under the name of the service key: the unnamed instance serves the
				// default (unkeyed) steps, the instance named "lab" serves the "lab" steps.
				worker.AddNetTillerSteps(configurationSectionName: "NetTiller", validateOptionsOnStart: true);
				worker.AddNetTillerSteps(configurationSectionName: "NetTiller:Lab", serviceKey: LAB_DOMAIN, validateOptionsOnStart: true);

				if (restConf)
				{
					_ = worker.AddNetTillerRestConfSteps();
				}

				if (netConf)
				{
					_ = worker.AddNetTillerNetConfSteps();
				}
			},
			configureOptions: options => options.GracefulStopTimeout = _gracefulStopTimeout);

		// The demonstration driver: does nothing unless Sample:Run names a scenario.
		services.AddOptions<SampleOptions>().BindConfiguration(SampleOptions.SECTION_NAME);
		services.AddHostedService<SampleDriver>();

		IHost app = builder.Build();

		await app.RunAsync().ConfigureAwait(false);
	}
}
