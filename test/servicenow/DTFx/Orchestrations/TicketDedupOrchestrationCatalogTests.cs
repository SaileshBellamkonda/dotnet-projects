// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

/// <summary>
/// Unit tests for the catalog of ticket-dedup orchestrations: the name and version of the default one, the conventions it follows, and the shape of the public bases a consumer derives from.
/// </summary>
/// <remarks>
/// These tests do not require the default orchestration to derive from <c>OrchestrationBase</c> directly, as the NetTiller catalog does: the public bases are abstract orchestrations on purpose, so the
/// default derives from them.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupOrchestrationCatalogTests
{
	private static IEnumerable<Type> OrchestrationTypes() => typeof(ServiceNowDTFxDurableTaskWorkerBuilderExtensions).Assembly.GetTypes()
		.Where(static type => type.GetCustomAttribute<OrchestrationAttribute>() is not null);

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
	/// Verifies the exact set of orchestration names and versions registered by the project, which are part of the public contract.
	/// </summary>
	[Fact]
	public void Orchestrations_HaveExpectedNamesAndVersions()
	{
		// Act
		string[] names = [.. OrchestrationTypes().Select(static type => type.GetCustomAttribute<OrchestrationAttribute>()!).Select(static attribute => $"{attribute.Name}@{attribute.Version}").Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["ITSM/Ticket/Dedup@V1"], names);
	}

	/// <summary>
	/// Verifies that the attribute of the default orchestration is built from the constants, and that the constants have the documented values.
	/// </summary>
	[Fact]
	public void DefaultOrchestration_TakesItsNameAndVersionFromTheConstants()
	{
		// Act
		OrchestrationAttribute attribute = typeof(TicketDedupOrchestration).GetCustomAttribute<OrchestrationAttribute>()!;

		// Assert
		Assert.Equal(ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME, attribute.Name);
		Assert.Equal(ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_VERSION, attribute.Version);
		Assert.Equal("ITSM/Ticket/Dedup", ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME);
		Assert.Equal("V1", ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_VERSION);
	}

	#endregion

	#region Conventions

	/// <summary>
	/// Verifies the conventions of every orchestration class: internal, sealed, derived from the public ticket-dedup base, with a constructor that takes only the JsonLogic engine (so the worker can create it
	/// from the container), and declaring no mutable field, because state that outlives a body execution is a replay hazard.
	/// </summary>
	[Fact]
	public void Orchestrations_FollowTheConventions()
	{
		// Act
		Type[] types = [.. OrchestrationTypes()];

		// Assert
		Assert.Single(types);
		foreach (Type type in types)
		{
			Assert.True(type.IsSealed, $"{type.Name} must be sealed.");
			Assert.False(type.IsPublic, $"{type.Name} must not be public.");
			Assert.True(DerivesFrom(type, typeof(TicketDedupOrchestrationBase<>)), $"{type.Name} must derive from TicketDedupOrchestrationBase<>.");
			Assert.NotNull(type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [typeof(IJsonLogicEngine)]));
			Assert.DoesNotContain(type.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly), static field => !field.IsInitOnly && !field.IsLiteral);
		}
	}

	/// <summary>
	/// Verifies that the public bases are abstract, carry no orchestration attribute (not even an inherited one), and have a protected constructor, so a base can neither be registered nor created by itself.
	/// </summary>
	/// <param name="baseType">One of the public base classes.</param>
	[Theory]
	[InlineData(typeof(TicketDedupOrchestrationBase))]
	[InlineData(typeof(TicketDedupOrchestrationBase<TicketDedupInputV1>))]
	public void PublicBases_AreAbstractAndCarryNoOrchestrationAttribute(Type baseType)
	{
		// Act and Assert
		ArgumentNullException.ThrowIfNull(baseType);
		Assert.True(baseType.IsPublic);
		Assert.True(baseType.IsAbstract);
		Assert.Null(baseType.GetCustomAttribute<OrchestrationAttribute>(inherit: false));
		Assert.Null(baseType.GetCustomAttribute<OrchestrationAttribute>(inherit: true));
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
		Type type = typeof(TicketDedupOrchestrationBase<>);
		const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		// Act
		MethodInfo execute = type.GetMethod("ExecuteAsync", all)!;
		MethodInfo resolve = type.GetMethod("ResolveDuplicatesAsync", all)!;
		MethodInfo validate = type.GetMethod("ValidateResolution", all)!;
		MethodInfo flatten = type.GetMethod("CreateResolveItems", all)!;
		MethodInfo activities = type.GetMethod("CreateResolveActivities", all)!;

		// Assert
		Assert.True(execute.IsFinal, "ExecuteAsync must be sealed.");
		Assert.True(execute.IsFamily);
		Assert.True(resolve.IsVirtual && resolve.IsFamily && !resolve.IsFinal, "ResolveDuplicatesAsync must be a protected virtual method.");
		Assert.True(validate.IsVirtual && validate.IsFamily && !validate.IsFinal, "ValidateResolution must be a protected virtual method.");
		Assert.True(flatten.IsStatic && flatten.IsFamily, "CreateResolveItems must be protected static.");
		Assert.True(activities.IsStatic && activities.IsFamily, "CreateResolveActivities must be protected static.");
	}

	#endregion
}
