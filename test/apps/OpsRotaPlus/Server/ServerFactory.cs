// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>
/// The service in process, configured only by the settings handed to it. <see cref="ValidSettings"/> is a configuration the
/// host accepts, so that a test changes the one thing it is about. Every value in it is invented.
/// </summary>
internal sealed class ServerFactory(IReadOnlyDictionary<string, string?> settings, string environment = "Production", Action<IServiceCollection>? services = null)
	: WebApplicationFactory<Program>
{
	/// <summary>A database nobody answers on, so that a host that never gets as far as its database can be started without one.</summary>
	public const string NO_DATABASE = "Host=127.0.0.1;Port=1;Username=test;Password=test;Database=test;Timeout=1";

	public const string ASSIGNMENT_GROUP = "6f1a2b3c-0000-4000-8000-000000000001";

	public const string FALLBACK_GROUP = "6f1a2b3c-0000-4000-8000-000000000002";

	public const string HOOK_TOKEN = "invented-alertmanager-token-0123456789abcdef";

	public static Dictionary<string, string?> ValidSettings(string connectionString = NO_DATABASE) => new(StringComparer.OrdinalIgnoreCase)
	{
		["ConnectionStrings:OpsRotaPlus"] = connectionString,
		["Authentication:Authority"] = "https://login.example.test",
		["Authentication:Audience"] = "opsrotaplus",
		["Authentication:Mode"] = "Oidc",
		["Authentication:Oidc:Authority"] = "https://login.example.test",
		["Authentication:Oidc:ClientId"] = "opsrotaplus-screens",
		// A name that never resolves: the screens of a test host show at once that the API cannot be reached.
		["OpsRotaPlusApi:BaseAddress"] = "https://api.invalid",
		["TestSecrets:SmtpPassword"] = "invented-smtp-password",
		["TestSecrets:HookToken"] = HOOK_TOKEN,
		["OpsRotaPlus:Notifications:Smtp:Host"] = "smtp.example.test",
		["OpsRotaPlus:Notifications:Smtp:FromAddress"] = "oncall@example.test",
		["OpsRotaPlus:Notifications:Smtp:UserName"] = "oncall@example.test",
		["OpsRotaPlus:Notifications:Smtp:Password"] = "secret:config:TestSecrets:SmtpPassword",
		["OpsRotaPlus:Escalation:FallbackGroupId"] = FALLBACK_GROUP,
		["OpsRotaPlus:Escalation:FallbackChannels:0"] = "Email",
		["OpsRotaPlus:Intake:FailureAssignmentGroupId"] = ASSIGNMENT_GROUP,
		["OpsRotaPlus:AcknowledgeLinks:PublicBaseAddress"] = "https://oncall.example.test",
		["OpsRotaPlus:Intake:Sources:alertmanager:Format"] = "Alertmanager",
		["OpsRotaPlus:Intake:Sources:alertmanager:DefaultAssignmentGroup"] = ASSIGNMENT_GROUP,
		["WorkflowApi:Webhooks:alertmanager:Scheme"] = "Bearer",
		["WorkflowApi:Webhooks:alertmanager:Secret"] = "secret:config:TestSecrets:HookToken",
		["WorkflowApi:Webhooks:alertmanager:DeduplicationWindow"] = "00:05:00",
	};

	// The factory stops the host while the entry point, which sees the stop, stops and disposes it too. The worker's second
	// stop then finds its pumps disposed. Only a test stops a host twice.
	public override async ValueTask DisposeAsync()
	{
		try
		{
			await base.DisposeAsync().ConfigureAwait(false);
		}
		catch (ObjectDisposedException)
		{
		}

		GC.SuppressFinalize(this);
	}

	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		builder.UseEnvironment(environment);

		// UseSetting reaches the configuration before the entry point reads it, which configuration added later would not.
		foreach ((string key, string? value) in settings)
		{
			builder.UseSetting(key, value);
		}

		// The worker creates its task hub when the host starts, so a host without a database gets a store in memory. The
		// refusals of the settings happen before that.
		if (settings.TryGetValue("ConnectionStrings:OpsRotaPlus", out string? connectionString) && connectionString == NO_DATABASE)
		{
			builder.ConfigureTestServices(static registrations => registrations.RemoveAll<IWorkflowStore>().AddInMemoryWorkflowStore(static options => options.HubName = "default"));
		}

		if (services is not null)
		{
			builder.ConfigureTestServices(services);
		}
	}
}
