// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the addresses of <see cref="WorkflowUiUrls.ForHub"/>: every hub-bound screen below the hub, the escaping of
/// what an address holds, and the instance ids that a browser would read as a path.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowHubUrlsTests
{
	private static readonly Uri _application = new("https://host/app/");

	[Theory]
	[InlineData("workflow", "workflow/")]
	[InlineData("", "")]
	[InlineData("/", "")]
	[InlineData("ops/wf", "ops/wf/")]
	[InlineData("/ops/wf/", "ops/wf/")]
	public void EveryAddress_IsBuiltBelowTheBaseAndTheHub(string basePath, string prefix)
	{
		WorkflowHubUrls urls = new WorkflowUiUrls(basePath).ForHub("orders");
		string root = prefix + "hubs/orders";

		Assert.Equal(root, urls.Dashboard);
		Assert.Equal(root + "/instances", urls.Instances);
		Assert.Equal(root + "/instances?status=Running", urls.InstancesWithStatus("Running"));
		Assert.Equal(root + "/start?from=order-42", urls.StartFrom("order-42"));
		Assert.Equal(root + "/start", urls.Start);
		Assert.Equal(root + "/runs", urls.Runs);
		Assert.Equal(root + "/entities", urls.Entities);
		Assert.Equal(root + "/entities/cleanup", urls.EntityCleanup);
		Assert.Equal(root + "/schedules", urls.Schedules);
		Assert.Equal(root + "/schedules/nightly%3Areport", urls.Schedule("nightly:report"));
		Assert.Equal(root + "/workers", urls.Workers);
		Assert.Equal(root + "/limits", urls.Limits);
		Assert.Equal(root + "/instances/order-42", urls.Instance("order-42"));
		Assert.Equal(root + "/entities/counter/key-1", urls.Entity("counter", "key-1"));
	}

	[Fact]
	public void AnEntityWithoutAKey_KeepsTheTrailingSlash()
		=> Assert.Equal("workflow/hubs/h/entities/counter/", new WorkflowUiUrls("workflow").ForHub("h").Entity("counter", string.Empty));

	[Fact]
	public void TheHub_IsEscapedAsOneSegment()
	{
		WorkflowHubUrls urls = new WorkflowUiUrls("workflow").ForHub("a b#c?d%e ü");

		Assert.Equal("workflow/hubs/a%20b%23c%3Fd%25e%20%C3%BC", urls.Dashboard);
		Assert.Equal("workflow/hubs/a%20b%23c%3Fd%25e%20%C3%BC/instances", urls.Instances);
		Assert.Equal("workflow/hubs/a%20b%23c%3Fd%25e%20%C3%BC/entities/counter/", urls.Entity("counter", string.Empty));
	}

	[Fact]
	public void AnInstanceId_IsEscapedOneSegmentAtATime()
	{
		WorkflowHubUrls urls = new WorkflowUiUrls("workflow").ForHub("h");

		Assert.Equal("workflow/hubs/h/instances/a%20b%23c%3Fd%25e/f/g", urls.Instance("a b#c?d%e/f/g"));
		Assert.Equal("workflow/hubs/h/instances/orders/2026/7", urls.Instance("orders/2026/7"));
		Assert.Equal("workflow/hubs/h/instances/%C3%BC/%E4%B8%96", urls.Instance("ü/世"));
	}

	[Fact]
	public void AnEntityNameAndKey_AreEscaped()
		=> Assert.Equal(
			"workflow/hubs/h/entities/a%20b%23c/k%3F%25/x%20y",
			new WorkflowUiUrls("workflow").ForHub("h").Entity("a b#c", "k?%/x y"));

	[Fact]
	public void TheStatusAndTheStartInstance_AreEscaped()
	{
		WorkflowHubUrls urls = new WorkflowUiUrls("workflow").ForHub("h");

		Assert.Equal("workflow/hubs/h/instances?status=a%20b%26c", urls.InstancesWithStatus("a b&c"));
		Assert.Equal("workflow/hubs/h/start?from=a%2Fb%20c", urls.StartFrom("a/b c"));
	}

	[Theory]
	[InlineData("workflow", "workflow/")]
	[InlineData("", "")]
	[InlineData("ops/wf", "ops/wf/")]
	public void AnInstanceIdThatIsADotSegment_LinksToTheListFilteredByIt(string basePath, string prefix)
	{
		WorkflowHubUrls urls = new WorkflowUiUrls(basePath).ForHub("h");

		foreach (string id in new[] { ".", "..", "a/../b", "./a", "a/.", "../..", "a/./b" })
		{
			string href = urls.Instance(id);
			Uri resolved = new(_application, href);

			Assert.Equal($"/app/{prefix}hubs/h/instances", resolved.AbsolutePath);
			Assert.Equal(id, WorkflowAddress.QueryValue(resolved.AbsoluteUri, InstanceFilters.ID_PARAMETER));
		}
	}

	[Theory]
	[InlineData("workflow", "workflow/")]
	[InlineData("", "")]
	[InlineData("ops/wf", "ops/wf/")]
	public void AnInstanceIdThatOnlyHoldsDots_KeepsItsOwnAddress(string basePath, string prefix)
	{
		WorkflowHubUrls urls = new WorkflowUiUrls(basePath).ForHub("h");

		foreach (string id in new[] { "a.b", "..x", "x..", ".hidden", "...", "a/..b/c", "a/b.", "v1.2/x" })
		{
			Uri resolved = new(_application, urls.Instance(id));

			Assert.Equal($"/app/{prefix}hubs/h/instances/{id}", resolved.AbsolutePath);
			Assert.True(string.IsNullOrEmpty(resolved.Query));
		}
	}

	[Theory]
	[InlineData("a b", null, "workflow/hubs/h/instances/a%20b")]
	[InlineData("a b", "e 1&x", "workflow/hubs/h/instances/a%20b?execution=e%201%26x")]
	[InlineData("a/../b", null, "workflow/hubs/h/instances?id=a%2F..%2Fb")]
	[InlineData("a/../b", "e-1", "workflow/hubs/h/instances?id=a%2F..%2Fb")]
	public void AnInstanceAddress_NamesAnExecution_OnlyWhereTheInstanceHasAPageOfItsOwn(string instanceId, string? executionId, string expected)
	{
		string href = new WorkflowUiUrls("workflow").ForHub("h").Instance(instanceId, executionId);

		Assert.Equal(expected, href);
	}

	[Fact]
	public void ADotSegmentThatIsEscaped_StillDoesNotReachAnotherPage()
	{
		// A browser folds %2e into a dot segment, so the escaped form of the id is never put into the path.
		string href = new WorkflowUiUrls("workflow").ForHub("h").Instance("a/%2e%2e/b");
		Uri resolved = new(_application, href);

		Assert.StartsWith("/app/workflow/hubs/h/instances/a/", resolved.AbsolutePath, StringComparison.Ordinal);
		Assert.Equal("a/%2e%2e/b", WorkflowAddress.PathOf(resolved.AbsoluteUri)["/app/workflow/hubs/h/instances/".Length..]);
	}

	[Theory]
	[InlineData("hubs")]
	[InlineData("admin")]
	[InlineData("orders.v2")]
	[InlineData("instances")]
	public void AHubNamedLikeASegmentOfTheAddresses_IsAccepted(string hub)
		=> Assert.Equal($"workflow/hubs/{hub}/instances", new WorkflowUiUrls("workflow").ForHub(hub).Instances);

	[Fact]
	public void AHubOf255Characters_IsAccepted()
		=> Assert.NotNull(new WorkflowUiUrls("workflow").ForHub(new string('h', 255)));

	[Theory]
	[InlineData("")]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("a/b")]
	[InlineData("a\\b")]
	[InlineData("a\u0001b")]
	[InlineData("a\nb")]
	public void AnInvalidHub_IsRefused(string hub)
		=> Assert.Throws<ArgumentException>(() => new WorkflowUiUrls("workflow").ForHub(hub));

	[Fact]
	public void AHubOf256Characters_IsRefused()
		=> Assert.Throws<ArgumentException>(() => new WorkflowUiUrls("workflow").ForHub(new string('h', 256)));

	[Fact]
	public void ANullHub_IsRefused()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowUiUrls("workflow").ForHub(null!));

	[Fact]
	public void NullArguments_AreRefused()
	{
		WorkflowHubUrls urls = new WorkflowUiUrls("workflow").ForHub("h");

		Assert.Throws<ArgumentNullException>(() => urls.InstancesWithStatus(null!));
		Assert.Throws<ArgumentNullException>(() => urls.StartFrom(null!));
		Assert.Throws<ArgumentNullException>(() => urls.Instance(null!));
		Assert.Throws<ArgumentNullException>(() => urls.Instance(null!, "e"));
		Assert.Throws<ArgumentNullException>(() => urls.Entity(null!, "k"));
		Assert.Throws<ArgumentNullException>(() => urls.Entity("n", null!));
	}
}
