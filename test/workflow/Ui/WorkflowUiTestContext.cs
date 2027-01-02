// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Bunit.TestDoubles;

using GoldBull.Workflow.Ui.Live;

using Lumeo;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Shared bUnit setup for every workflow page and component test: the Lumeo services, loose JS interop (bUnit runs no
/// JS, and Lumeo calls into it during render), a signed-in user, the workflow module registered as a host
/// registers it, and fakes such as <see cref="FakeWorkflowApiClient"/> in place of the module's
/// clients.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Base class for public xUnit test classes; must be public so they can derive from it.")]
public abstract class WorkflowUiTestContext : BunitContext
{
	/// <summary>Initializes the shared service registrations every derived test class needs.</summary>
	protected WorkflowUiTestContext()
		: this(settings: [])
	{
	}

	/// <summary>
	/// Initializes the shared service registrations with settings of the workflow module. The module reads some of them,
	/// such as the base path, once, when it is registered: a test that needs another value derives a context that passes it.
	/// </summary>
	/// <param name="settings">Settings that replace or add to those of <see cref="Configuration"/>.</param>
	protected WorkflowUiTestContext(params (string Key, string? Value)[] settings)
	{
		ArgumentNullException.ThrowIfNull(settings);

		Services.AddLumeo();
		JSInterop.Mode = JSRuntimeMode.Loose;
		Authorization = AddAuthorization();
		Authorization.SetAuthorized("operator");

		// Registered first, so that the module keeps it: no stream or timer runs behind a screen under test.
		Services.AddSingleton<IWorkflowLiveService>(LiveService);
		Services.AddWorkflowUi(Configuration(settings));
		Services.AddSingleton<IWorkflowApiClient>(ApiClient);
		Services.AddSingleton<IWorkflowAdminApiClient>(AdminClient);
		Services.AddSingleton<IWorkflowScheduleApiClient>(ScheduleClient);
		Services.AddSingleton<IWorkflowConnectorApiClient>(ConnectorClient);
		Services.AddSingleton<IWorkflowLimitApiClient>(LimitClient);
	}

	/// <summary>Gets the fake the component under test resolves for <see cref="IWorkflowApiClient"/>.</summary>
	protected FakeWorkflowApiClient ApiClient { get; } = new();

	/// <summary>Gets the fake the component under test resolves for <see cref="IWorkflowLiveService"/>.</summary>
	protected FakeWorkflowLiveService LiveService { get; } = new();

	/// <summary>Gets the fake the component under test resolves for <see cref="IWorkflowAdminApiClient"/>.</summary>
	protected FakeWorkflowAdminApiClient AdminClient { get; } = new();

	/// <summary>Gets the fake the component under test resolves for <see cref="IWorkflowScheduleApiClient"/>.</summary>
	protected FakeWorkflowScheduleApiClient ScheduleClient { get; } = new();

	/// <summary>Gets the fake the component under test resolves for <see cref="IWorkflowConnectorApiClient"/>.</summary>
	protected FakeWorkflowConnectorApiClient ConnectorClient { get; } = new();

	/// <summary>Gets the fake the component under test resolves for <see cref="IWorkflowLimitApiClient"/>.</summary>
	protected FakeWorkflowLimitApiClient LimitClient { get; } = new();

	/// <summary>Gets the signed-in user of the test.</summary>
	private protected BunitAuthorizationContext Authorization { get; }

	/// <summary>
	/// Renders the provider in which the confirmations open. Rendering closes the service collection of the context, so
	/// call it once everything is registered.
	/// </summary>
	/// <returns>The provider, in whose markup a confirmation appears.</returns>
	private protected IRenderedComponent<OverlayProvider> RenderOverlays() => Render<OverlayProvider>();

	/// <summary>
	/// Enters a text into the JSON editor of a component, as the editor in the browser reports it. bUnit runs no script, so
	/// the editor has no text box of its own here.
	/// </summary>
	/// <param name="cut">The rendered component that holds one JSON editor.</param>
	/// <param name="text">The text to enter.</param>
	/// <returns>A task that completes once the component has taken the text.</returns>
	private protected static Task TypeJsonAsync<TComponent>(IRenderedComponent<TComponent> cut, string text)
		where TComponent : class, Microsoft.AspNetCore.Components.IComponent
		=> cut.InvokeAsync(() => cut.FindComponent<CodeEditor>().Instance.OnEditorChange(text));

	/// <summary>
	/// Makes the discovery document offer some features to a user who holds every policy but the denied ones. Call it before
	/// the first render: the answer is kept.
	/// </summary>
	/// <param name="features">The names of the features the deployment offers.</param>
	/// <param name="deniedPolicies">The names of the policies the user does not satisfy.</param>
	private protected void OfferFeatures(string[] features, params string[] deniedPolicies)
		=> ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = features.ToDictionary(static feature => feature, static _ => true, StringComparer.Ordinal),
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, policy => !deniedPolicies.Contains(policy), StringComparer.Ordinal),
		});

	/// <summary>Builds the configuration of a host that serves the hub <c>default</c> and mounts the screens at <c>workflow</c>.</summary>
	/// <param name="settings">Further settings, or replacements of the three above; a <see langword="null"/> value leaves the default of the option.</param>
	/// <returns>The configuration.</returns>
	internal static IConfiguration Configuration(params (string Key, string? Value)[] settings)
	{
		Dictionary<string, string?> values = new(StringComparer.Ordinal)
		{
			["WorkflowUi:DefaultTaskHub"] = "default",
			["WorkflowUi:BasePath"] = "workflow",
			["WorkflowApi:BaseAddress"] = "http://localhost/unused",
		};

		foreach ((string key, string? value) in settings)
		{
			// Nothing for the base path is the default of the option, which is the application base; a null in the
			// configuration would instead bind as a base that is not a path.
			if (value is null && key == "WorkflowUi:BasePath")
			{
				values.Remove(key);
				continue;
			}

			values[key] = value;
		}

		return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
	}
}
