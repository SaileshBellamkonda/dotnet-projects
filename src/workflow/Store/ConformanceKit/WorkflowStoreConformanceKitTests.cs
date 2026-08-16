// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Guards the conformance kit's own public contract — the shape every provider's test project binds against.
/// </summary>
/// <remarks>
/// Unlike <see cref="WorkflowStoreConformanceTests"/>, this class does not derive from it and needs no
/// <see cref="IWorkflowStoreFactory"/>: it asserts on the kit's authoring surface itself, not on a running store. A
/// change here that breaks a provider's own test project (for example, an added required constructor parameter)
/// is exactly what these tests are meant to catch before it ships.
/// </remarks>
public sealed class WorkflowStoreConformanceKitTests
{
	/// <summary>
	/// <see cref="WorkflowStoreConformanceTests"/> is abstract, so it can only run when a provider's test
	/// project supplies a concrete subclass — the kit itself can never be instantiated and executed directly.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowStoreConformanceTests_IsAbstract_SoOnlyAProviderSuppliedFactoryCanRunIt()
	{
		Assert.True(typeof(WorkflowStoreConformanceTests).IsAbstract);
	}

	/// <summary>
	/// <see cref="WorkflowStoreConformanceTests"/> exposes exactly one constructor, and it takes a single
	/// <see cref="IWorkflowStoreFactory"/> parameter — the one shape every provider's subclass must satisfy.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowStoreConformanceTests_HasExactlyOneConstructor_TakingAnIWorkflowStoreFactory()
	{
		ConstructorInfo[] constructors = typeof(WorkflowStoreConformanceTests).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

		ConstructorInfo constructor = Assert.Single(constructors);
		ParameterInfo parameter = Assert.Single(constructor.GetParameters());
		Assert.Equal(typeof(IWorkflowStoreFactory), parameter.ParameterType);
	}

	/// <summary>
	/// <see cref="IWorkflowStoreFactory"/>'s public surface is exactly one property, <c>LeaseDuration</c> of
	/// type <see cref="TimeSpan"/>, and one method, <c>CreateStoreAsync</c> returning
	/// <c>Task&lt;IWorkflowStore&gt;</c> — an added or changed member here is exactly the kind of break this
	/// test exists to catch.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IWorkflowStoreFactory_ExposesExactlyTheMembersAProviderMustImplement()
	{
		MemberInfo[] members = [.. typeof(IWorkflowStoreFactory).GetMembers(BindingFlags.Instance | BindingFlags.Public).Where(m => m.MemberType is MemberTypes.Property or MemberTypes.Method)];

		PropertyInfo leaseDuration = Assert.Single(members.OfType<PropertyInfo>());
		Assert.Equal(nameof(IWorkflowStoreFactory.LeaseDuration), leaseDuration.Name);
		Assert.Equal(typeof(TimeSpan), leaseDuration.PropertyType);

		MethodInfo createStore = Assert.Single(members.OfType<MethodInfo>(), m => !m.IsSpecialName);
		Assert.Equal(nameof(IWorkflowStoreFactory.CreateStoreAsync), createStore.Name);
		Assert.Equal(typeof(Task<IWorkflowStore>), createStore.ReturnType);
	}
}
