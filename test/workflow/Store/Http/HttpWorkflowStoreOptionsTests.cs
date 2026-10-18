// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the two <c>HttpClient.Timeout</c>-vs-<c>receiveTimeout</c> guards this provider adds: registration-time
/// (a non-positive <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/>) and call-time (a
/// <c>receiveTimeout</c> that would meet or exceed it) both fail loudly rather than surfacing later as a confusing
/// <see cref="TaskCanceledException"/> mid-claim.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
	Justification = "Ownership of the HttpClient transfers into HttpWorkflowStore's constructor, which the analyzer does not trace - the same known gap WorkflowStoreHttpServiceCollectionExtensions.CreateStore documents.")]
public sealed class HttpWorkflowStoreOptionsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ANonPositiveHttpClientTimeout_ThrowsAtResolution()
	{
		ServiceCollection services = new();
		services.AddHttpWorkflowStore(options =>
		{
			options.BaseAddress = new Uri("https://workflow-api.internal");
			options.HubName = "default";
			options.ApiKey = "key";
			options.HttpClientTimeout = TimeSpan.Zero;
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IWorkflowStore>());
	}

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData(null)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ABlankHubName_ThrowsAtResolution_NamingTheProperty(string? hubName)
	{
		ServiceCollection services = new();
		services.AddHttpWorkflowStore(options =>
		{
			options.BaseAddress = new Uri("https://workflow-api.internal");
			options.HubName = hubName!;
			options.ApiKey = "key";
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IWorkflowStore>());

		Assert.Contains("HttpWorkflowStoreOptions.HubName", thrown.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AReceiveTimeoutMeetingOrExceedingTheHttpClientTimeout_ThrowsBeforeAnyCall(bool exceedsRatherThanMeets)
	{
		FakeWorkflowStoreApiClient client = new();
		TimeSpan httpClientTimeout = TimeSpan.FromSeconds(30);
		TimeSpan receiveTimeout = exceedsRatherThanMeets ? httpClientTimeout + TimeSpan.FromSeconds(1) : httpClientTimeout;
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", httpClientTimeout);

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
			() => store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, receiveTimeout, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}
}
