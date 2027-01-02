// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components.Routing;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers what each page of a task hub needs: a user who lacks a right the page names gets the access-denied view and the
/// page asks the API for nothing; a user who holds the rights sees the page.
/// </summary>
/// <remarks>
/// The table below is the list of pages: a page that names its rights adds a row of its address and the policies it needs.
/// Each policy is taken away alone, so that one missing right is enough to refuse.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowPageAccessTests : WorkflowUiTestContext
{
	// The call a page makes at once when it is shown, or null for a page that reads nothing until the user asks.
	private static readonly (string Route, string[] Rights, string? Call)[] _pages =
	[
		("workflow/hubs/default/instances", [WorkflowApiPolicyNames.WORKFLOWS_LIST], "list:default"),
		("workflow/hubs/default/instances/i-1", [WorkflowApiPolicyNames.WORKFLOWS_READ], "get:default:i-1"),
		("workflow/hubs/default/start", [WorkflowApiPolicyNames.WORKFLOWS_CREATE], null),
		("workflow/hubs/default/runs", [WorkflowApiPolicyNames.WORKFLOWS_LIST, WorkflowApiPolicyNames.WORKFLOWS_READ], null),
		("workflow/hubs/default/entities", [WorkflowApiPolicyNames.ENTITIES_READ], "entities:default"),
		("workflow/hubs/default/entities/counter/a", [WorkflowApiPolicyNames.ENTITIES_READ], "entity:default:counter:a"),
		("workflow/hubs/default/entities/cleanup", [WorkflowApiPolicyNames.ENTITIES_CLEAN], null),
		("workflow/hubs/default/workers", [WorkflowApiPolicyNames.WORKERS_READ], null),
		("workflow/hubs/default/limits", [WorkflowApiPolicyNames.LIMITS_READ], null),
		("workflow/admin/hubs", [WorkflowApiPolicyNames.ADMIN], null),
		("workflow/admin/keys", [WorkflowApiPolicyNames.ADMIN], null),
		("workflow/admin/maintenance", [WorkflowApiPolicyNames.ADMIN], null),
	];

	// What the deployment offers for the page: the administration pages need the admin routes mapped, which is not a right.
	private static readonly string[] _adminFeatures =
	[
		WorkflowApiFeatureNames.ADMIN,
		WorkflowApiFeatureNames.ADMIN_API_KEYS,
		WorkflowApiFeatureNames.ADMIN_MAINTENANCE,
	];

	/// <summary>Gets one row for each right of each page in the table.</summary>
	public static TheoryData<string, string> EveryRightOfEveryPage
	{
		get
		{
			TheoryData<string, string> rows = [];

			foreach ((string route, string[] rights, _) in _pages)
			{
				foreach (string right in rights)
				{
					rows.Add(route, right);
				}
			}

			return rows;
		}
	}

	/// <summary>Gets one row for each page in the table.</summary>
	public static TheoryData<string, string?> EveryPage
	{
		get
		{
			TheoryData<string, string?> rows = [];

			foreach ((string route, _, string? call) in _pages)
			{
				rows.Add(route, call);
			}

			return rows;
		}
	}

	[Theory]
	[MemberData(nameof(EveryRightOfEveryPage))]
	public void AUserWithoutARightThePageNeeds_GetsAccessDenied_AndThePageAsksForNothing(string route, string right)
	{
		ArgumentNullException.ThrowIfNull(route);
		OfferFeatures(FeaturesOf(route), right);

		IRenderedComponent<Router> cut = this.RenderRoute(route);

		Assert.Equal("Access denied", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Contains("You do not have permission to open this page.", cut.Markup, StringComparison.Ordinal);
		Assert.Equal(["hubs", "entrypoint:default"], ApiClient.Calls);
	}

	[Theory]
	[MemberData(nameof(EveryPage))]
	public void AUserWithEveryRight_SeesThePage(string route, string? call)
	{
		ArgumentNullException.ThrowIfNull(route);
		OfferFeatures(FeaturesOf(route));

		IRenderedComponent<Router> cut = this.RenderRoute(route);

		// A page that reads nothing at once is proved built by its own heading, in place of the refusal.
		cut.WaitForAssertion(() =>
		{
			if (call is not null)
			{
				Assert.Contains(call, ApiClient.Calls);
			}
			else
			{
				Assert.NotEmpty(cut.FindAll("h1"));
			}
		});
		Assert.DoesNotContain("Access denied", cut.Markup, StringComparison.Ordinal);
	}

	private static string[] FeaturesOf(string route) => route.Contains("/admin/", StringComparison.Ordinal) ? _adminFeatures : [];

	[Fact]
	public void TheDashboard_NeedsNoRight_SoItOpensForAUserWhoHoldsNone()
	{
		OfferFeatures([], [.. WorkflowApiPolicyNames.All]);

		IRenderedComponent<Router> cut = this.RenderRoute("workflow/hubs/default");

		cut.WaitForAssertion(() => Assert.Contains("counts:default", ApiClient.Calls));
		Assert.DoesNotContain("Access denied", cut.Markup, StringComparison.Ordinal);
	}
}
