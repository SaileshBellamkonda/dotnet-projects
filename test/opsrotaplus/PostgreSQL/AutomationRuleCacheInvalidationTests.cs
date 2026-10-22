// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves <see cref="IOpsRotaPlusDataOperations.GetActiveAutomationRulesCachedAsync"/> never serves a stale list
/// once <see cref="IOpsRotaPlusDataOperations.CreateAutomationRuleAsync"/>, <c>UpdateAutomationRuleAsync</c>,
/// <c>DeactivateAutomationRuleAsync</c>, or <c>DeleteAutomationRuleAsync</c> has changed the underlying data.
/// </summary>
/// <remarks>
/// Runs against a real PostgreSQL container, not a fake - the defect this guards against (a 30-minute cache with no invalidation path at all)
/// is a real cross-call staleness defect that a fake/in-memory double could not reproduce, since the whole point is
/// that the cached value and the freshly-queried value can disagree.
/// <para>
/// Each test builds its own <see cref="IOpsRotaPlusDataOperations"/> instance (own rule cache, per the
/// production type's own per-instance cache scoping) and its own uniquely-named rule, so tests never interfere
/// with each other's cache state even though they share one container's <c>AUTOMATION_RULES</c> table - assertions
/// only ever check "our rule is/isn't in the returned list," never the list's exact contents or count.
/// </para>
/// </remarks>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class AutomationRuleCacheInvalidationTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateAutomationRuleAsync_InvalidatesTheActiveRulesCache()
	{
		await using ServiceProvider provider = CreateServiceProvider();
		IOpsRotaPlusDataOperations dataOperations = provider.GetRequiredService<IOpsRotaPlusDataOperations>();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string description = $"cache-create-{Guid.NewGuid():N}";

		IReadOnlyList<AutomationRule> beforeCreate = await dataOperations.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(true);
		Assert.DoesNotContain(beforeCreate, rule => rule.Description == description);

		await dataOperations.CreateAutomationRuleAsync(CreateRequest(description), cancellationToken).ConfigureAwait(true);

		IReadOnlyList<AutomationRule> afterCreate = await dataOperations.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(true);
		Assert.Contains(afterCreate, rule => rule.Description == description);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateAutomationRuleAsync_InvalidatesTheActiveRulesCache()
	{
		await using ServiceProvider provider = CreateServiceProvider();
		IOpsRotaPlusDataOperations dataOperations = provider.GetRequiredService<IOpsRotaPlusDataOperations>();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string originalDescription = $"cache-update-original-{Guid.NewGuid():N}";
		string updatedDescription = $"cache-update-updated-{Guid.NewGuid():N}";

		Guid ruleId = await dataOperations.CreateAutomationRuleAsync(CreateRequest(originalDescription), cancellationToken).ConfigureAwait(true);

		IReadOnlyList<AutomationRule> beforeUpdate = await dataOperations.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(true);
		Assert.Contains(beforeUpdate, rule => rule.Description == originalDescription);

		bool updated = await dataOperations
			.UpdateAutomationRuleAsync(new AutomationRuleUpdateRequest { Id = ruleId, Description = updatedDescription }, cancellationToken)
			.ConfigureAwait(true);
		Assert.True(updated);

		IReadOnlyList<AutomationRule> afterUpdate = await dataOperations.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(true);
		Assert.DoesNotContain(afterUpdate, rule => rule.Description == originalDescription);
		Assert.Contains(afterUpdate, rule => rule.Description == updatedDescription);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeactivateAutomationRuleAsync_InvalidatesTheActiveRulesCache()
	{
		await using ServiceProvider provider = CreateServiceProvider();
		IOpsRotaPlusDataOperations dataOperations = provider.GetRequiredService<IOpsRotaPlusDataOperations>();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string description = $"cache-deactivate-{Guid.NewGuid():N}";

		Guid ruleId = await dataOperations.CreateAutomationRuleAsync(CreateRequest(description), cancellationToken).ConfigureAwait(true);

		IReadOnlyList<AutomationRule> beforeDeactivate = await dataOperations.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(true);
		Assert.Contains(beforeDeactivate, rule => rule.Description == description);

		bool deactivated = await dataOperations.DeactivateAutomationRuleAsync(ruleId, cancellationToken).ConfigureAwait(true);
		Assert.True(deactivated);

		IReadOnlyList<AutomationRule> afterDeactivate = await dataOperations.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(true);
		Assert.DoesNotContain(afterDeactivate, rule => rule.Description == description);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteAutomationRuleAsync_InvalidatesTheActiveRulesCache()
	{
		await using ServiceProvider provider = CreateServiceProvider();
		IOpsRotaPlusDataOperations dataOperations = provider.GetRequiredService<IOpsRotaPlusDataOperations>();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string description = $"cache-delete-{Guid.NewGuid():N}";

		Guid ruleId = await dataOperations.CreateAutomationRuleAsync(CreateRequest(description), cancellationToken).ConfigureAwait(true);

		IReadOnlyList<AutomationRule> beforeDelete = await dataOperations.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(true);
		Assert.Contains(beforeDelete, rule => rule.Description == description);

		bool deleted = await dataOperations.DeleteAutomationRuleAsync(ruleId, cancellationToken).ConfigureAwait(true);
		Assert.True(deleted);

		IReadOnlyList<AutomationRule> afterDelete = await dataOperations.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(true);
		Assert.DoesNotContain(afterDelete, rule => rule.Description == description);
	}

	/// <summary>Builds a provider that resolves <see cref="IOpsRotaPlusDataOperations"/> through the real DI registration path, not <c>new</c> directly - the type is <see langword="internal"/>, so this test can't even spell <c>ILogger&lt;OpsRotaPlusDataOperations&gt;</c> to register one; the open generic registers a <see cref="NullLogger{T}"/> for whatever closed type the container ends up resolving. The caller disposes the provider.</summary>
	private ServiceProvider CreateServiceProvider()
	{
		ServiceCollection services = [];
		services.AddSingleton(fixture.DataSource);
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddOpsRotaPlusPostgreSQL();

		return services.BuildServiceProvider();
	}

	/// <summary>
	/// A minimal, valid <see cref="AutomationRuleCreateRequest"/> - <c>Tool</c>/<c>ToolConfig</c> must satisfy
	/// <c>CHK_AUTOMATION_TOOL_CONFIG</c> (a <c>workflow</c>-tool row needs both <c>workflow_name</c> and
	/// <c>workflow_version</c> keys present in <c>TOOL_CONFIG</c>), or the insert/update fails the check constraint.
	/// </summary>
	private static AutomationRuleCreateRequest CreateRequest(string description) => new()
	{
		Description = description,
		Tool = AutomationTool.Workflow,
		ToolConfig = JsonNode.Parse("""{"workflow_name":"test-workflow","workflow_version":"1.0"}""")!,
	};
}
