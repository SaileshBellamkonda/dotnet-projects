// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// Signs in to the host in the WebAssembly render mode through a real (local, test-owned) identity provider, and reaches
/// a real secured API from the browser: the calls go through the host's forwarder, which adds the user's token.
/// </summary>
/// <remarks>
/// The sign-in happens on the server, so the browser never holds a token and needs no CORS. The host is served over
/// https, because its sign-in cookies are secure.
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmOidcBrowserTests
{
	private const string ISSUER = "https://local-test-idp";
	private const string AUDIENCE = "workflow-api-tests";
	private const string SCOPE = "openid profile workflow.discovery.read workflow.workflows.list workflow.workflows.read workflow.logs.read";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADeepLink_SignsInAndTheBrowsersCallsReachTheApiWithTheUsersToken()
	{
		const string InstanceId = "selenium-wasm-oidc-1";

		using RSA rsa = RSA.Create(2048);
		RsaSecurityKey signingKey = new(rsa) { KeyId = "wasm-selenium-test-key" };

		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri authority = identityProvider.StartOnRealKestrelServer(signingKey, ISSUER, AUDIENCE);

			using WorkflowApiFactory apiFactory = new(WorkflowApiFactory.SecuredSettings());
			Uri apiBaseAddress = apiFactory.StartOnRealKestrelServer(
				new FakeWorkflowStore
				{
					Snapshot = new WorkflowSnapshot
					{
						Instance = new WorkflowInstanceId { InstanceId = InstanceId, ExecutionId = "e-1" },
						Name = "SeleniumWasmOidc",
						Status = WorkflowStatus.Running,
						CreatedTime = DateTime.UtcNow,
						LastUpdatedTime = DateTime.UtcNow,
					},
				},
				new FakeWorkflowClient(),
				localJwtSigningKey: (signingKey, ISSUER, AUDIENCE));

			using WorkflowServerFactory serverFactory = new(
				workflowApiBaseAddress: apiBaseAddress,
				renderMode: UiRenderMode.WebAssembly,
				identityProvider: authority,
				scope: SCOPE);
			serverFactory.UseHttpsKestrel();
			serverFactory.StartServer();

			using WasmWorkflowBrowser page = new(serverFactory.ClientOptions.BaseAddress);

			page.Open($"/hubs/default/instances/{InstanceId}");

			// The graph is marked ready by its script, which runs only once the page is interactive: what it draws then
			// was read in the browser, through the forwarder.
			page.WaitForInteractiveGraph();
			page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.NavigationLinkTo("hubs/default/instances")), "the navigation to be listed");

			Assert.True(page.IsAt($"/hubs/default/instances/{InstanceId}"));
			Assert.DoesNotContain("Could not load", page.MainText, StringComparison.Ordinal);
		}
	}
}
