// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Unit tests for the catalog of orchestrations: names, versions, conventions, and worker registration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrchestrationCatalogTests
{
	private static IEnumerable<Type> OrchestrationTypes() => typeof(NetTillerDTFxDurableTaskWorkerBuilderExtensions).Assembly.GetTypes()
		.Where(static type => type.GetCustomAttribute<OrchestrationAttribute>() is not null);

	#region Names and versions

	/// <summary>
	/// Verifies the exact set of orchestration names and versions, which are part of the public contract.
	/// </summary>
	[Fact]
	public void Orchestrations_HaveExpectedNamesAndVersions()
	{
		// Act
		string[] names = [.. OrchestrationTypes().Select(static type => type.GetCustomAttribute<OrchestrationAttribute>()!).Select(static attribute => $"{attribute.Name}@{attribute.Version}").Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"NetTiller/Config/Backup@V2",
				"NetTiller/Config/Push@V2",
				"NetTiller/Device/RunCommands@V2",
				"NetTiller/Device/WaitUntilReachable@V2",
				"NetTiller/Fleet/Backup@V2",
				"NetTiller/Fleet/Push@V2",
				"NetTiller/Fleet/RunCommands@V2",
				"NetTiller/Fleet/ScheduledBackup@V2",
				"NetTiller/Port/Down@V2",
			],
			names);
	}

	/// <summary>
	/// Verifies that the constants name exactly the registered orchestrations, that every name has a version constant of <c>V2</c>, and that names are unique and under the <c>NetTiller/</c> prefix.
	/// </summary>
	[Fact]
	public void Constants_MatchTheOrchestrationAttributes()
	{
		// Arrange
		FieldInfo[] fields = [.. typeof(NetTillerDTFxConstants).GetFields(BindingFlags.Public | BindingFlags.Static).Where(static field => field.IsLiteral)];
		string[] nameFields = [.. fields.Where(static field => field.Name.StartsWith("ORCH_", StringComparison.Ordinal) && field.Name.EndsWith("_NAME", StringComparison.Ordinal)).Select(static field => field.Name)];

		// Act
		string[] names = [.. nameFields.Select(field => (string)fields.Single(f => f.Name == field).GetRawConstantValue()!)];
		string[] versions = [.. nameFields.Select(field => (string)fields.Single(f => f.Name == field[..^"_NAME".Length] + "_VERSION").GetRawConstantValue()!)];

		// Assert
		Assert.Equal(9, names.Length);
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.All(names, static name => Assert.StartsWith("NetTiller/", name, StringComparison.Ordinal));
		Assert.All(versions, static version => Assert.Equal("V2", version));
		Assert.Equal(
			names.Order(StringComparer.Ordinal),
			OrchestrationTypes().Select(static type => type.GetCustomAttribute<OrchestrationAttribute>()!.Name!).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the <c>ORCH_*</c> constants of <see cref="NetTillerDTFxConstants"/> are exactly the names and versions of the <c>[Orchestration]</c> attributes: every attribute is a constant pair, every constant
	/// pair is used by one attribute, and each name has a version constant of its own (so an attribute whose version does not match its name's version constant, or a constant nobody uses, fails here).
	/// </summary>
	[Fact]
	public void Orchestrations_UseTheNamedConstantsAndEveryConstantIsUsed()
	{
		// Arrange
		FieldInfo[] fields = [.. typeof(NetTillerDTFxConstants).GetFields(BindingFlags.Public | BindingFlags.Static)];
		string[] constantNames = [.. fields.Where(static field => field.Name.StartsWith("ORCH_", StringComparison.Ordinal) && field.Name.EndsWith("_NAME", StringComparison.Ordinal)).Select(static field => field.Name)];
		(string Name, string Version)[] constants = [.. constantNames.Select(name =>
		(
			Name: (string)fields.Single(field => field.Name == name).GetRawConstantValue()!,
			Version: (string)fields.Single(field => field.Name == $"{name[..^"_NAME".Length]}_VERSION").GetRawConstantValue()!
		)).Order()];

		// Act
		(string Name, string Version)[] attributes = [.. OrchestrationTypes().Select(static type => type.GetCustomAttribute<OrchestrationAttribute>()!).Select(static attribute => (attribute.Name!, attribute.Version!)).Order()];

		// Assert
		Assert.NotEmpty(constants);
		Assert.Equal(constants, attributes);
		Assert.Equal(constants.Length, constants.Distinct().Count());
	}

	#endregion

	#region Conventions

	/// <summary>
	/// Verifies the conventions of every orchestration class: internal, sealed, deriving from the DTFx base with a parameterless constructor (so the worker can create it without services), and declaring no mutable field, because state that outlives a body execution is a replay hazard.
	/// </summary>
	[Fact]
	public void Orchestrations_FollowTheConventions()
	{
		// Act
		Type[] types = [.. OrchestrationTypes()];

		// Assert
		Assert.Equal(9, types.Length);
		foreach (Type type in types)
		{
			Assert.True(type.IsSealed, $"{type.Name} must be sealed.");
			Assert.False(type.IsPublic, $"{type.Name} must not be public.");
			Assert.True(type.BaseType!.IsGenericType && type.BaseType.GetGenericTypeDefinition() == typeof(OrchestrationBase<,>), $"{type.Name} must derive from OrchestrationBase<,>.");
			Assert.NotNull(type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, Type.EmptyTypes));
			Assert.DoesNotContain(type.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly), static field => !field.IsInitOnly && !field.IsLiteral);
		}
	}

	#endregion

	#region Registration

	/// <summary>
	/// Verifies that the registration extension rejects a null builder and returns the builder it was given.
	/// </summary>
	[Fact]
	public void AddNetTillerOrchestrations_NullBuilder_ThrowsAndOtherwiseChains()
	{
		// Arrange
		DurableTaskWorkerBuilder builder = new(new ServiceCollection());

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerDTFxDurableTaskWorkerBuilderExtensions.AddNetTillerOrchestrations(null!));
		Assert.Same(builder, builder.AddNetTillerOrchestrations());
	}

	#endregion
}
