// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.IdentityModel.Tokens;

using OpenQA.Selenium;

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// A real browser applies the content security policy of the host in the Server render mode: the screens, the circuit and
/// the sign-in and sign-out pages work, and the console reports no blocked resource.
/// </summary>
/// <remarks>
/// <para>
/// The console is read because a browser blocks a resource silently as far as the page is concerned: only the console says
/// that a policy refused it. That is why only the browsers with a console log, those made on Chromium, are driven.
/// </para>
/// <para>
/// The sign-in round trip also settles whether the policy may ever name <c>form-action</c>: the sign-out form posts to the
/// host, which redirects to the identity provider.
/// </para>
/// </remarks>
[Collection(nameof(SeleniumWorkflowCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class SecurityPolicyBrowserTests
{
	private const string INSTANCE_ID = "order-42";
	private const string ISSUER = "https://local-test-idp";
	private const string AUDIENCE = "workflow-api-tests";
	private const string SCOPE = "openid profile workflow.discovery.read workflow.workflows.list workflow.workflows.read workflow.logs.read";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheScreens_RunUnderThePolicy_WithoutABlockedResource()
	{
		WorkflowSnapshot snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, INSTANCE_ID);
		FakeWorkflowStore store = new()
		{
			QueryResult = new WorkflowQueryResult { Instances = [snapshot] },
			Snapshot = snapshot,
			History = RunFixtures.History(ending: null),
		};
		using WorkflowHost host = WorkflowHost.Start(store, new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress, BrowserKind.Chrome);

		page.Open("/");
		page.WaitUntilInteractive();
		page.WaitUntil(() => page.IsShown(WorkflowBrowser.NavigationLinkTo("hubs/default/instances")), "the menu");
		page.ClickUntil(WorkflowBrowser.NavigationLinkTo("hubs/default/instances"), () => page.IsAt("/hubs/default/instances"), "the instances of the menu");
		page.WaitForText(INSTANCE_ID);
		page.ClickUntil(WorkflowBrowser.LinkTo($"hubs/default/instances/{INSTANCE_ID}"), () => page.IsAt($"/hubs/default/instances/{INSTANCE_ID}"), "the page of the instance");
		page.WaitForHeading(RunFixtures.WORKFLOW_NAME);
		page.WaitForInteractiveGraph();

		AssertNoPolicyViolation(page.TakeConsole());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheSignInAndTheSignOut_RunUnderThePolicy_WithoutABlockedResource()
	{
		using RSA rsa = RSA.Create(2048);
		RsaSecurityKey signingKey = new(rsa) { KeyId = "server-selenium-policy-key" };

		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri authority = identityProvider.StartOnRealKestrelServer(signingKey, ISSUER, AUDIENCE);

			using WorkflowApiFactory apiFactory = new(WorkflowApiFactory.SecuredSettings());
			Uri apiBaseAddress = apiFactory.StartOnRealKestrelServer(
				new FakeWorkflowStore { Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, INSTANCE_ID) },
				new FakeWorkflowClient(),
				localJwtSigningKey: (signingKey, ISSUER, AUDIENCE));

			using WorkflowServerFactory serverFactory = new(workflowApiBaseAddress: apiBaseAddress, identityProvider: authority, scope: SCOPE);
			serverFactory.UseHttpsKestrel();
			serverFactory.StartServer();

			using WorkflowBrowser page = new(serverFactory.ClientOptions.BaseAddress);
			TimeSpan signInTimeout = TimeSpan.FromSeconds(60);

			page.Open($"/hubs/default/instances/{INSTANCE_ID}");
			page.WaitUntil(() => page.IsShown(WorkflowBrowser.NavigationLinkTo("hubs/default/instances")), "the navigation to be listed", signInTimeout);
			List<string> console = [.. page.TakeConsole()];

			// The page that asks, and the form it posts to the host, which redirects to the identity provider.
			page.Open("/authentication/logout");
			page.WaitUntil(() => page.IsShown(By.CssSelector("form button[type='submit']")), "the sign-out confirmation", signInTimeout);
			page.Click(By.CssSelector("form button[type='submit']"));
			page.WaitUntil(() => identityProvider.EndSessionHints.Count > 0, "the identity provider to be told of the sign-out", signInTimeout);
			page.WaitUntil(() => page.IsShown(By.CssSelector("body")), "a page after the sign-out", signInTimeout);
			console.AddRange(page.TakeConsole());

			AssertNoPolicyViolation(console);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheJsonEditor_IsStyledUnderThePolicy_WithoutABlockedResource()
	{
		using WorkflowHost host = WorkflowHost.Start(new FakeWorkflowStore(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress, BrowserKind.Chrome);
		By editor = By.CssSelector("[data-testid='json-editor'] .cm-editor");

		page.Open("/hubs/default/start");
		page.WaitUntilInteractive();
		page.WaitUntil(() => page.IsShown(editor), "the code editor to build itself");

		// The base theme of the editor makes it a flex column; without its style sheet it is a block.
		page.WaitUntil(() => Equals("flex", page.Script("return getComputedStyle(document.querySelector(\"[data-testid='json-editor'] .cm-editor\")).display;")), "the style sheet of the code editor to apply");
		AssertNoPolicyViolation(page.TakeConsole());
	}

	private static void AssertNoPolicyViolation(IEnumerable<string> console)
	{
		string[] violations = [.. console.Where(static line => line.Contains("Content Security Policy", StringComparison.OrdinalIgnoreCase) || line.Contains("Refused to", StringComparison.OrdinalIgnoreCase))];

		Assert.True(violations.Length == 0, "The browser blocked a resource:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}
}
