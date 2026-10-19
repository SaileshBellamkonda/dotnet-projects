// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using AngleSharp.Dom;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// Shared bUnit setup of the approval screen tests: the Lumeo services, a signed-in user, the workflow module and the
/// inbox registered as a host registers them, and fakes in place of the permissions and the approval client.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Base class for public xUnit test classes; must be public so they can derive from it.")]
public abstract class ApprovalsUiTestContext : BunitContext
{
	/// <summary>Registers the services every derived test class needs.</summary>
	protected ApprovalsUiTestContext()
	{
		Services.AddLumeo();
		JSInterop.Mode = JSRuntimeMode.Loose;
		AddAuthorization().SetAuthorized("approver");
		Services.AddWorkflowUi(Configuration());

		// Replaced before the inbox is added, which brings a provider of its own that asks the workflow module's one.
		Services.RemoveAll<IUiPermissionProvider>();
		Services.AddScoped<IUiPermissionProvider>(_ => Permissions);
		Services.AddWorkflowApprovalsUi();
		Services.AddSingleton<IWorkflowApprovalApiClient>(ApprovalClient);
		AddNoHubList(Services);
	}

	/// <summary>
	/// Registers a workflow API client that refuses the list of hubs and answers nothing else, in place of the one the module
	/// registers, which needs a credential. The screens' gate asks for the list first; with none, the discovery of the hub, here
	/// answered by <see cref="Permissions"/>, decides.
	/// </summary>
	/// <param name="services">The services of the host under test.</param>
	internal static void AddNoHubList(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.RemoveAll<IWorkflowApiClient>();
		services.AddSingleton(DispatchProxy.Create<IWorkflowApiClient, HubListRefusal>());
	}

	/// <summary>Gets the fake behind the approval screens.</summary>
	protected FakeWorkflowApprovalApiClient ApprovalClient { get; } = new();

	/// <summary>Gets the fake of the workflow module's permissions.</summary>
	protected FakeWorkflowPermissions Permissions { get; } = new();

	/// <summary>
	/// Renders the provider in which the confirmations open. Rendering closes the service collection of the context, so
	/// call it once everything is registered.
	/// </summary>
	/// <returns>The provider, in whose markup a confirmation appears.</returns>
	private protected IRenderedComponent<OverlayProvider> RenderOverlays() => Render<OverlayProvider>();

	/// <summary>Builds the configuration of a host that serves the hub <c>default</c> and mounts the screens at <c>workflow</c>.</summary>
	/// <returns>The configuration.</returns>
	internal static IConfiguration Configuration() => new ConfigurationBuilder()
		.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["WorkflowUi:DefaultTaskHub"] = "default",
			["WorkflowUi:BasePath"] = "workflow",
			["WorkflowApi:BaseAddress"] = "http://localhost/unused",
		})
		.Build();

	/// <summary>Answers the list of hubs with 403; every other call is not expected by these tests.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by DispatchProxy.")]
	[SuppressMessage("Performance", "CA1852", Justification = "DispatchProxy derives a class from this one, so it cannot be sealed.")]
	private class HubListRefusal : DispatchProxy
	{
		/// <inheritdoc/>
		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			ArgumentNullException.ThrowIfNull(targetMethod);

			if (targetMethod.Name != nameof(IWorkflowApiClient.ListHubsAsync))
			{
				throw new NotSupportedException($"The approval screens do not call {targetMethod.Name}.");
			}

			return Task.FromResult(Refusal());
		}

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
			Justification = "Ownership transfers to the returned ApiResponse<T>.")]
		private static ApiResponse<HubListResponse> Refusal()
			=> new(new HttpResponseMessage(HttpStatusCode.Forbidden) { RequestMessage = new HttpRequestMessage() }, default!, new RefitSettings());
	}

	/// <summary>Finds the button that reads exactly <paramref name="text"/>.</summary>
	/// <typeparam name="TComponent">The type of the rendered component.</typeparam>
	/// <param name="cut">The rendered component.</param>
	/// <param name="text">The text of the button.</param>
	/// <returns>The button.</returns>
	internal static IElement Button<TComponent>(IRenderedComponent<TComponent> cut, string text)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
		=> cut.FindAll("button").Single(button => button.TextContent.Trim() == text);

	/// <summary>Gets whether a button that reads exactly <paramref name="text"/> is shown.</summary>
	/// <typeparam name="TComponent">The type of the rendered component.</typeparam>
	/// <param name="cut">The rendered component.</param>
	/// <param name="text">The text of the button.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	internal static bool HasButton<TComponent>(IRenderedComponent<TComponent> cut, string text)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
		=> cut.FindAll("button").Any(button => button.TextContent.Trim() == text);
}
