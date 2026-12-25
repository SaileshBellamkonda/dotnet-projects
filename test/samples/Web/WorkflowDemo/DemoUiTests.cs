// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using GoldBull.Ui.Components;
using GoldBull.Web.WorkflowDemo.Orders;
using GoldBull.Web.WorkflowDemo.Support;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>The screens' app beside the API app, in one process.</summary>
[Trait("Category", "Docker")]
[Collection(DemoCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DemoUiTests(DemoFixture fixture)
{
	[Theory]
	[InlineData("hubs/orders")]
	[InlineData("hubs/orders/instances")]
	[InlineData("hubs/orders/runs")]
	[InlineData("hubs/orders/start")]
	[InlineData("hubs/orders/entities")]
	[InlineData("hubs/orders/workers")]
	[InlineData("hubs/orders/approvals")]
	[InlineData("hubs/platform/schedules")]
	[InlineData("admin/hubs")]
	[InlineData("admin/maintenance")]
	public async Task AScreen_Answers(string path)
	{
		using HttpClient client = Screens();

		using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task TheRootAddress_LeadsToTheDefaultHub()
	{
		using HttpClient client = Screens();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		// The client followed the redirects, so this is where the root address led: to the shell's start page, then to the hub.
		Assert.Equal("/hubs/orders", response.RequestMessage!.RequestUri!.AbsolutePath);
	}

	[Theory]
	[InlineData("workflow/instances")]
	[InlineData("instances")]
	public async Task TheAddressesOfBefore_AnswerNotFound(string path)
	{
		using HttpClient client = Screens();

		using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task TheScriptsAndStyleSheetsOfAScreen_AreServed()
	{
		using HttpClient client = Screens();
		string page = await client.GetStringAsync(new Uri("hubs/orders", UriKind.Relative), TestContext.Current.CancellationToken);

		List<string> assets = [.. Asset().Matches(page).Select(static match => match.Groups["path"].Value)];

		Assert.Contains(assets, static path => path.Contains("blazor.web", StringComparison.Ordinal));
		Assert.Contains(assets, static path => path.Contains("GoldBull.Workflow.Ui", StringComparison.Ordinal));
		foreach (string asset in assets)
		{
			using HttpResponseMessage response = await client.GetAsync(new Uri(asset, UriKind.Relative), TestContext.Current.CancellationToken);
			Assert.True(response.IsSuccessStatusCode, $"{asset}: {response.StatusCode}");
		}
	}

	[Fact]
	public async Task AScreen_ShowsWhatTheApiAppHolds()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(ReturnAndRefundWorkflow.NAME, id, new ReturnInput { OrderId = id });
		await orders.UntilStageAsync(id, ReturnAndRefundWorkflow.RECEIVED_EVENT);
		using HttpClient client = Screens();

		string page = await client.GetStringAsync(new Uri($"hubs/orders/instances/{id}", UriKind.Relative), TestContext.Current.CancellationToken);

		// The name of the workflow is nowhere in the address: the screen read it from the API.
		Assert.Contains(ReturnAndRefundWorkflow.NAME, page, StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheStartFormOfANewCustomer_IsBuiltFromItsSchema()
	{
		AsyncServiceScope scope = fixture.Demo.Ui.Services.CreateAsyncScope();
		await using ConfiguredAsyncDisposable disposeScope = scope.ConfigureAwait(true);
		HtmlRenderer renderer = new(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
		await using ConfiguredAsyncDisposable disposeRenderer = renderer.ConfigureAwait(true);

		string form = await renderer.Dispatcher.InvokeAsync(async () =>
		{
			HtmlRootComponent component = await renderer.RenderComponentAsync<SchemaForm>(ParameterView.FromDictionary(new Dictionary<string, object?>
			{
				[nameof(SchemaForm.Schema)] = OnboardCustomerWorkflow.INPUT_SCHEMA,
			})).ConfigureAwait(true);
			return component.ToHtmlString();
		});

		Assert.Contains("Customer name", form, StringComparison.Ordinal);
		Assert.Contains("Send a welcome", form, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AnUnknownAddressOfTheApi_IsNotAnsweredByAScreen()
	{
		using HttpClient client = new() { BaseAddress = fixture.Demo.ApiAddress };

		using HttpResponseMessage response = await client.GetAsync(new Uri("v1/api/orders/nothing-here", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.DoesNotContain("<html", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task TheTwoApps_ListenOnAddressesOfTheirOwn()
	{
		using HttpClient client = Screens();

		using HttpResponseMessage response = await client.GetAsync(new Uri("v1/api/hubs", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.NotEqual(fixture.Demo.ApiAddress.Port, fixture.Demo.UiAddress.Port);
		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	private HttpClient Screens() => new() { BaseAddress = fixture.Demo.UiAddress };

	[GeneratedRegex("<(?:script|link)[^>]*?\\s(?:src|href)=\"(?<path>[^\"]+\\.(?:js|css))\"", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Asset();
}
