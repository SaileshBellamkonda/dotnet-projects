// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.CodeDom.Compiler;
using System.Diagnostics;
using System.Reflection;

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// Tests of the attributes on the code the generator wrote into this assembly, read through reflection from the compiled result.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GeneratedAttributeTests
{
	private const BindingFlags ALL_MEMBERS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

	/// <summary>
	/// A generated log method is generated code, not user code for the debugger, and excluded from code coverage.
	/// </summary>
	[Fact]
	public void GeneratedMethod_CarriesGeneratedCodeNonUserCodeAndCoverageExclusion()
	{
		// Arrange
		MethodInfo method = typeof(BehaviorLog).GetMethod(nameof(BehaviorLog.OrderPlaced), ALL_MEMBERS)!;

		// Act & Assert
		Assert.NotNull(method.GetCustomAttribute<GeneratedCodeAttribute>());
		Assert.NotNull(method.GetCustomAttribute<DebuggerNonUserCodeAttribute>());
		Assert.NotNull(method.GetCustomAttribute<System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute>());
	}

	/// <summary>
	/// The state struct carries the three attributes, which cover its constructor, rendering and property members.
	/// </summary>
	[Fact]
	public void GeneratedStateStruct_CarriesGeneratedCodeNonUserCodeAndCoverageExclusion()
	{
		// Arrange
		Type state = typeof(BehaviorLog).GetNestedType("__OrderPlacedLocalizedLogState", BindingFlags.NonPublic)!;

		// Act & Assert
		Assert.NotNull(state);
		Assert.True(state.IsValueType);
		Assert.NotNull(state.GetCustomAttribute<GeneratedCodeAttribute>());
		Assert.NotNull(state.GetCustomAttribute<DebuggerNonUserCodeAttribute>());
		Assert.NotNull(state.GetCustomAttribute<System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute>());
	}

	/// <summary>
	/// The culture resolver carries the three attributes, and the fields it works on carry <c>GeneratedCodeAttribute</c> alone.
	/// </summary>
	[Fact]
	public void GeneratedCultureResolver_CarriesTheAttributes_AndItsFieldsOnlyGeneratedCode()
	{
		// Arrange
		MethodInfo resolver = typeof(BehaviorLog).GetMethod("__ResolveLocalizedLogSlot", ALL_MEMBERS)!;
		FieldInfo cultures = typeof(BehaviorLog).GetField("__LocalizedLogCultures", ALL_MEMBERS)!;

		// Act & Assert
		Assert.NotNull(resolver.GetCustomAttribute<GeneratedCodeAttribute>());
		Assert.NotNull(resolver.GetCustomAttribute<DebuggerNonUserCodeAttribute>());
		Assert.NotNull(resolver.GetCustomAttribute<System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute>());
		Assert.NotNull(cultures.GetCustomAttribute<GeneratedCodeAttribute>());
		Assert.Null(cultures.GetCustomAttribute<DebuggerNonUserCodeAttribute>());
		Assert.Null(cultures.GetCustomAttribute<System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute>());
	}

	/// <summary>
	/// The user's own partial type is not marked: only what the generator wrote is, so the hand-written members and the
	/// declaration stay user code.
	/// </summary>
	[Fact]
	public void TheDeclaringType_IsNotMarked()
	{
		// Arrange & Act
		Type declaring = typeof(BehaviorLog);

		// Assert
		Assert.Null(declaring.GetCustomAttribute<GeneratedCodeAttribute>());
		Assert.Null(declaring.GetCustomAttribute<DebuggerNonUserCodeAttribute>());
		Assert.Null(declaring.GetCustomAttribute<System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute>());
	}
}
