// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Workflows;

/// <summary>
/// Unit tests for the catalog of ticket-dedup workflows: the name and version of the default one, the conventions it follows, and the shape of the public bases a consumer derives from.
/// </summary>
/// <remarks>
/// These tests do not require the default workflow to derive from <c>WorkflowBase</c> directly, as the NetTiller catalog does: the public bases are abstract workflows on purpose, so the
/// default derives from them.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupWorkflowCatalogTests
{
	private static IEnumerable<Type> WorkflowTypes() => typeof(WorkflowStepsServiceNowWorkerBuilderExtensions).Assembly.GetTypes()
		.Where(static type => type.GetCustomAttribute<WorkflowAttribute>() is not null);

	private static bool DerivesFrom(Type type, Type openGenericBase)
	{
		for (Type? current = type.BaseType; current is not null; current = current.BaseType)
		{
			if (current.IsGenericType && current.GetGenericTypeDefinition() == openGenericBase)
			{
				return true;
			}
		}

		return false;
	}

	#region Names and versions

	/// <summary>
	/// Verifies the exact set of workflow names and versions registered by the project, which are part of the public contract.
	/// </summary>
	[Fact]
	public void Workflows_HaveExpectedNamesAndVersions()
	{
		// Act
		string[] names = [.. WorkflowTypes().Select(static type => type.GetCustomAttribute<WorkflowAttribute>()!).Select(static attribute => $"{attribute.Name}@{attribute.Version}").Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["ITSM/Ticket/Dedup@V1"], names);
	}

	/// <summary>
	/// Verifies that the attribute of the default workflow is built from the constants, and that the constants have the documented values.
	/// </summary>
	[Fact]
	public void DefaultWorkflow_TakesItsNameAndVersionFromTheConstants()
	{
		// Act
		WorkflowAttribute attribute = typeof(TicketDedupWorkflow).GetCustomAttribute<WorkflowAttribute>()!;

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME, attribute.Name);
		Assert.Equal(ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_VERSION, attribute.Version);
		Assert.Equal("ITSM/Ticket/Dedup", ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME);
		Assert.Equal("V1", ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_VERSION);
	}

	#endregion

	#region Conventions

	/// <summary>
	/// Verifies the conventions of every workflow class: internal, sealed, derived from the public ticket-dedup base, with a constructor that takes only the JsonLogic engine (so the worker can create it
	/// from the container), and declaring no mutable field, because state that outlives a body execution is a replay hazard.
	/// </summary>
	[Fact]
	public void Workflows_FollowTheConventions()
	{
		// Act
		Type[] types = [.. WorkflowTypes()];

		// Assert
		Assert.Single(types);
		foreach (Type type in types)
		{
			Assert.True(type.IsSealed, $"{type.Name} must be sealed.");
			Assert.False(type.IsPublic, $"{type.Name} must not be public.");
			Assert.True(DerivesFrom(type, typeof(TicketDedupWorkflowBase<>)), $"{type.Name} must derive from TicketDedupWorkflowBase<>.");
			Assert.NotNull(type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [typeof(IJsonLogicEngine)]));
			Assert.DoesNotContain(type.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly), static field => !field.IsInitOnly && !field.IsLiteral);
		}
	}

	/// <summary>
	/// Verifies that the public bases are abstract, carry no workflow attribute (not even an inherited one), and have a protected constructor, so a base can neither be registered nor created by itself.
	/// </summary>
	/// <param name="baseType">One of the public base classes.</param>
	[Theory]
	[InlineData(typeof(TicketDedupWorkflowBase))]
	[InlineData(typeof(TicketDedupWorkflowBase<TicketDedupInputV1>))]
	public void PublicBases_AreAbstractAndCarryNoWorkflowAttribute(Type baseType)
	{
		// Assert
		ArgumentNullException.ThrowIfNull(baseType);
		Assert.True(baseType.IsPublic);
		Assert.True(baseType.IsAbstract);
		Assert.Null(baseType.GetCustomAttribute<WorkflowAttribute>(inherit: false));
		Assert.Null(baseType.GetCustomAttribute<WorkflowAttribute>(inherit: true));
		ConstructorInfo constructor = Assert.Single(baseType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));
		Assert.True(constructor.IsFamily, "The constructor must be protected.");
		Assert.Equal([typeof(IJsonLogicEngine)], constructor.GetParameters().Select(static parameter => parameter.ParameterType));
	}

	/// <summary>
	/// Verifies the extension surface of the generic base: the flow is sealed, and the resolution, its check, the flattening, and the client factory are the protected members a consumer overrides or calls.
	/// </summary>
	[Fact]
	public void GenericBase_SealsTheFlowAndExposesTheExtensionPoints()
	{
		// Arrange
		Type type = typeof(TicketDedupWorkflowBase<>);
		const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		// Act
		MethodInfo execute = type.GetMethod("ExecuteAsync", all)!;
		MethodInfo resolve = type.GetMethod("ResolveDuplicatesAsync", all)!;
		MethodInfo validate = type.GetMethod("ValidateResolution", all)!;
		MethodInfo flatten = type.GetMethod("CreateResolveItems", all)!;
		MethodInfo steps = type.GetMethod("CreateResolveSteps", all)!;

		// Assert
		Assert.True(execute.IsFinal, "ExecuteAsync must be sealed.");
		Assert.True(execute.IsFamily);
		Assert.True(resolve.IsVirtual && resolve.IsFamily && !resolve.IsFinal, "ResolveDuplicatesAsync must be a protected virtual method.");
		Assert.True(validate.IsVirtual && validate.IsFamily && !validate.IsFinal, "ValidateResolution must be a protected virtual method.");
		Assert.True(flatten.IsStatic && flatten.IsFamily, "CreateResolveItems must be protected static.");
		Assert.True(steps.IsStatic && steps.IsFamily, "CreateResolveSteps must be protected static.");
	}

	#endregion
}
