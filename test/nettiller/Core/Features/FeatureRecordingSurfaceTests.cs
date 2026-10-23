// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests that the operations a verb claims with (select, add, remove and update), the names they are given and the read of the features in force are part of the public surface, so that a package written by a third party claims an item the way
/// the verbs of the core do, and that the helpers only the core uses stay internal.
/// </summary>
/// <remarks>
/// The members a package needs are pinned by name as present, and the helpers only the core uses are pinned by name as absent from the public surface. A member that a later change adds to a type does not fail these tests, because
/// widening the surface is not a breaking change; promoting one of the named internal helpers does, because narrowing it again would be.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureRecordingSurfaceTests
{
	private const BindingFlags DECLARED_PUBLIC = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly;

	private const BindingFlags PUBLIC_STATIC = BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly;

	private static readonly Assembly _core = typeof(NetTillerClient).Assembly;

	private static string[] PublicMemberNames(Type type) =>
		[
			.. type.GetMembers(DECLARED_PUBLIC)
				.Where(static member => member is ConstructorInfo
					|| (member is MethodInfo method && !method.IsSpecialName)
					|| member is PropertyInfo
					|| member is FieldInfo
					|| member is EventInfo)
				.Select(static member => member.Name)
				.Order(StringComparer.Ordinal),
		];

	/// <summary>
	/// Verifies that each type of the claim surface is a public static class, exported from the assembly of the core, in the namespace of its folder.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <param name="expectedNamespace">The namespace.</param>
	[Theory]
	[InlineData(typeof(FeatureOperations), "GoldBull.NetTiller.Core.Features")]
	[InlineData(typeof(FeatureNames), "GoldBull.NetTiller.Core.Features")]
	[InlineData(typeof(FeatureRecording), "GoldBull.NetTiller.Core.Features")]
	public void ClaimSurfaceType_IsAPublicStaticClassOfTheCore(Type type, string expectedNamespace)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);

		// Act
		bool exported = _core.GetExportedTypes().Contains(type);

		// Assert
		Assert.True(type.IsPublic);
		Assert.True(exported);
		Assert.True(type.IsAbstract && type.IsSealed);
		Assert.Equal(expectedNamespace, type.Namespace);
	}

	/// <summary>
	/// Verifies that the feature operations publish the four claims.
	/// </summary>
	[Fact]
	public void FeatureOperations_PublicMembers_IncludeTheClaims()
	{
		// Arrange
		string[] required = ["Add", "Remove", "Select", "Update"];

		// Act
		string[] members = PublicMemberNames(typeof(FeatureOperations));

		// Assert
		Assert.All(required, name => Assert.Contains(name, members));
	}

	/// <summary>
	/// Verifies that the default selection, the update of an item that is always there, the keys of an implementation type, the recording helpers, the reports and the texts of the findings of the feature operations stay internal.
	/// </summary>
	[Fact]
	public void FeatureOperations_HelpersAndTexts_StayInternal()
	{
		// Arrange
		string[] internals =
		[
			"SelectDefault",
			"UpdateBuiltIn",
			"KeyOf",
			"RecordAdded",
			"RecordRemoved",
			"RecordUpdated",
			"ReportNothingToRemove",
			"ReportNothingToUpdate",
			"ReportProblem",
			"ReportInformation",
			"SELECTED_FROM_TWO_BUILDERS",
			"SELECTION_REPLACED",
			"SELECTION_REPLACED_OF_ANOTHER_OWNER",
			"ADDED_BY_ANOTHER_OWNER",
			"NOTHING_TO_REMOVE",
			"NOTHING_TO_UPDATE",
			"APPLIES_TO_EVERY_DOMAIN",
		];

		// Act
		string[] members = PublicMemberNames(typeof(FeatureOperations));

		// Assert
		Assert.All(internals, name => Assert.DoesNotContain(name, members));
	}

	/// <summary>
	/// Verifies that the feature names publish the check, the refusal and the key of a type.
	/// </summary>
	[Fact]
	public void FeatureNames_PublicMembers_IncludeTheCheckTheRefusalAndTheKeyOfAType()
	{
		// Arrange
		string[] required = ["IsValidName", "OfType", "Require"];

		// Act
		string[] members = PublicMemberNames(typeof(FeatureNames));

		// Assert
		Assert.All(required, name => Assert.Contains(name, members));
		Assert.NotNull(typeof(FeatureNames).GetMethod("OfType", PUBLIC_STATIC, [typeof(Type)]));
	}

	/// <summary>
	/// Verifies that the key with a kind and the fingerprint of the feature names stay internal.
	/// </summary>
	[Fact]
	public void FeatureNames_KeyWithAKindAndTheFingerprint_StayInternal()
	{
		// Act
		string[] members = PublicMemberNames(typeof(FeatureNames));
		MethodInfo? keyWithAKind = typeof(FeatureNames).GetMethod("OfType", PUBLIC_STATIC, [typeof(string), typeof(Type)]);

		// Assert
		Assert.Null(keyWithAKind);
		Assert.DoesNotContain("WithFingerprint", members);
	}

	/// <summary>
	/// Verifies that the recording helpers publish the two writes and the read of the features in force, and no declaration of a seam.
	/// </summary>
	[Fact]
	public void FeatureRecording_PublicMembers_AreTheWritesAndTheRead()
	{
		// Arrange
		string[] required = ["Effective", "RecordFeature", "RecordFinding"];

		// Act
		string[] members = PublicMemberNames(typeof(FeatureRecording));

		// Assert
		Assert.All(required, name => Assert.Contains(name, members));
		Assert.DoesNotContain("DeclareSeam", members);
	}

	/// <summary>
	/// Verifies that the read of the features in force is a plain static method and not an extension method, because an extension method on a feature builder is a verb for the verb-convention rule and needs a verb name.
	/// </summary>
	[Fact]
	public void FeatureRecording_Effective_IsNotAnExtensionMethod()
	{
		// Arrange
		MethodInfo effective = Assert.Single(typeof(FeatureRecording).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly), static method => method.Name == "Effective");

		// Act
		bool isExtension = effective.IsDefined(typeof(ExtensionAttribute), inherit: false);

		// Assert
		Assert.False(isExtension);
		Assert.Equal(typeof(IReadOnlyList<FeatureRecord>), effective.ReturnType);
		Assert.Equal([typeof(IFeatureBuilder)], [.. effective.GetParameters().Select(static parameter => parameter.ParameterType)]);
	}

	/// <summary>
	/// Verifies that the types that only the core reads stay internal: the feature log, the owner constant of the core, the scope builder, the default set and its groups, the validator, the driver model and the sink registrations.
	/// </summary>
	/// <param name="type">The type.</param>
	[Theory]
	[InlineData(typeof(FeatureLog))]
	[InlineData(typeof(FeatureOwners))]
	[InlineData(typeof(ScopeBuilder))]
	[InlineData(typeof(DefaultSet))]
	[InlineData(typeof(FeatureValidator))]
	[InlineData(typeof(DriverFeatureKeys))]
	[InlineData(typeof(DriverModel))]
	[InlineData(typeof(DriverEntry))]
	[InlineData(typeof(DefaultGroup))]
	[InlineData(typeof(DefaultGroups))]
	[InlineData(typeof(SinkRegistrations))]
	public void CoreOnlyType_StaysInternal(Type type)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);

		// Act
		bool visible = type.IsVisible;

		// Assert
		Assert.False(visible);
	}
}
