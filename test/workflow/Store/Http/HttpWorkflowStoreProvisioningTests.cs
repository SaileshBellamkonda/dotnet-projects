// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// What a provisioned <see cref="HttpWorkflowStore"/> leaves behind once it is disposed.
/// </summary>
/// <remarks>
/// The in-process API host a provisioned store talks to is configured through process-wide environment variables, which its
/// factory removes when it is disposed. A store that does not take the host down with it leaves those variables for every host
/// built later in the same test run.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
[Collection(nameof(HttpStorePostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class HttpWorkflowStoreProvisioningTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DisposingTheStore_RemovesWhatTheProvisionedHostSetInTheEnvironment()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string hubName = $"provisioning-{Guid.NewGuid():N}";
		string variable = $"WorkflowApi__TaskHubs__{hubName}__ConnectionString";

		HttpWorkflowStore store = await HttpWorkflowStoreProvisioning.CreateStoreAsync(fixture, hubName, cancellationToken).ConfigureAwait(true);
		Assert.NotNull(Environment.GetEnvironmentVariable(variable));

		await store.DisposeAsync().ConfigureAwait(true);

		Assert.Null(Environment.GetEnvironmentVariable(variable));
	}
}
