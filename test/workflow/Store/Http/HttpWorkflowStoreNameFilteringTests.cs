// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Pins that no store of this repository claims name filtering except the PostgreSQL one.
/// </summary>
/// <remarks>
/// The HTTP store sends its queries as JSON, which leaves the name patterns out (they are not part of the JSON form), so a
/// server asked through it would answer with every name. Declaring the marker would make the API trust it. The in-memory and
/// test doubles filter nothing either.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpWorkflowStoreNameFilteringTests
{
	[Fact]
	public void HttpWorkflowStore_DoesNotDeclareNameFiltering()
		=> Assert.False(typeof(IWorkflowNameFilteringStore).IsAssignableFrom(typeof(HttpWorkflowStore)));

	[Fact]
	public void NoTypeOfTheHttpStoreTheKitOrTheTestDoubles_DeclaresNameFiltering()
	{
		Assembly[] assemblies =
		[
			typeof(HttpWorkflowStore).Assembly,
			typeof(InMemoryWorkflowApprovalStore).Assembly,
			typeof(FakeWorkflowStore).Assembly,
			typeof(HttpWorkflowStoreNameFilteringTests).Assembly,
		];

		// The API tests declare three doubles that filter on purpose, so that the name handling of the routes can be proved
		// against a store that promises it. They are named here, so any other type that declares the marker still fails.
		string[] intentionalDoubles =
		[
			"GoldBull.Workflow.Api.NameFilteringWorkflowStore",
			"GoldBull.Workflow.Api.NameFilteringApprovalWorkflowStore",
			"GoldBull.Workflow.Api.NameFilteringScheduleWorkflowStore",
		];

		string[] declaring = [.. assemblies
			.SelectMany(static assembly => assembly.GetTypes())
			.Where(static type => type != typeof(IWorkflowNameFilteringStore) && typeof(IWorkflowNameFilteringStore).IsAssignableFrom(type))
			.Select(static type => type.FullName!)
			.Where(name => !intentionalDoubles.Contains(name))];

		Assert.Empty(declaring);
	}
}
