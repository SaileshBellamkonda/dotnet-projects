// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// Signs in to the host through a real (local, test-owned) identity provider and reaches a real secured API instance
/// with the user's token, in the Server render mode.
/// </summary>
/// <remarks>
/// <c>WasmOidcBrowserTests</c> proves the same for the WebAssembly render mode, where the browser's calls go through the
/// host. The host is served over https, because its sign-in cookies are secure.
/// </remarks>
[Collection(nameof(SeleniumWorkflowCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowOidcTests
{
	private const string ISSUER = "https://local-test-idp";
	private const string AUDIENCE = "workflow-api-tests";
	private const string SCOPE = "openid profile workflow.discovery.read workflow.workflows.list workflow.workflows.read workflow.logs.read";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADeepLink_SignsInAndShowsTheInstanceReadWithTheUsersToken()
	{
		const string InstanceId = "selenium-oidc-1";

		using RSA rsa = RSA.Create(2048);
		RsaSecurityKey signingKey = new(rsa) { KeyId = "server-selenium-test-key" };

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
						Name = "SeleniumOidc",
						Status = WorkflowStatus.Running,
						CreatedTime = DateTime.UtcNow,
						LastUpdatedTime = DateTime.UtcNow,
					},
				},
				new FakeWorkflowClient(),
				localJwtSigningKey: (signingKey, ISSUER, AUDIENCE));

			using WorkflowServerFactory serverFactory = new(workflowApiBaseAddress: apiBaseAddress, identityProvider: authority, scope: SCOPE);
			serverFactory.UseHttpsKestrel();
			serverFactory.StartServer();

			using WorkflowBrowser page = new(serverFactory.ClientOptions.BaseAddress);

			page.Open($"/hubs/default/instances/{InstanceId}");

			// Longer than usual: three hosts start and a sign-in crosses between two of them first.
			TimeSpan signInTimeout = TimeSpan.FromSeconds(60);

			// The graph is marked ready by its script, which runs only once the page is interactive: what it draws was
			// read by the circuit, with the token the host keeps for this user.
			page.WaitUntil(() => page.IsShown(WorkflowBrowser.ReadyGraph), "the run graph to be interactive", signInTimeout);
			page.WaitUntil(() => page.IsShown(WorkflowBrowser.NavigationLinkTo("hubs/default/instances")), "the navigation to be listed", signInTimeout);

			Assert.True(page.IsAt($"/hubs/default/instances/{InstanceId}"));
			Assert.DoesNotContain("Could not load", page.MainText, StringComparison.Ordinal);
		}
	}
}
