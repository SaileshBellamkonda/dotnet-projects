// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

using System.Reflection;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureSeams"/>: the well-known seam ids and the kind of each.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureSeamsTests
{
	private static List<string> Seams() =>
	[
		.. typeof(FeatureSeams).GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(static field => field.IsLiteral && field.FieldType == typeof(string))
			.Select(static field => (string)field.GetRawConstantValue()!),
	];

	private static readonly (string Seam, SeamKind Kind)[] _kinds =
	[
		(FeatureSeams.SESSION_PROTOCOL, SeamKind.ExclusivePerKey),
		(FeatureSeams.MANAGEMENT_CAPABILITY, SeamKind.Multi),
		(FeatureSeams.TRANSPORT_DECORATOR, SeamKind.Ordered),
		(FeatureSeams.DRIVER, SeamKind.Keyed),
		(FeatureSeams.PLATFORM_DATA, SeamKind.Keyed),
		(FeatureSeams.DEVICE_TYPE_DETECTOR, SeamKind.Exclusive),
		(FeatureSeams.CONFIG_RULE, SeamKind.Multi),
		(FeatureSeams.OUTPUT_PARSER, SeamKind.Exclusive),
		(FeatureSeams.STRUCTURED_PARSER, SeamKind.Ordered),
		(FeatureSeams.CREDENTIAL_PROVIDER, SeamKind.Exclusive),
		(FeatureSeams.SECRET_DECODER, SeamKind.Keyed),
		(FeatureSeams.GOVERNANCE, SeamKind.Multi),
		(FeatureSeams.TRANSCRIPT_SINK, SeamKind.Multi),
		(FeatureSeams.HEALTH_CHECK, SeamKind.Multi),
		(FeatureSeams.CAPABILITY_PROVIDER, SeamKind.Multi),
		(FeatureSeams.STATE_SOURCE, SeamKind.Ordered),
		(FeatureSeams.INVENTORY_SOURCE, SeamKind.Ordered),
		(FeatureSeams.LEASE_COORDINATOR, SeamKind.Exclusive),
		(FeatureSeams.SESSION_FACTORY, SeamKind.Exclusive),
		(FeatureSeams.CONNECT_RETRY_POLICY, SeamKind.Exclusive),
		(FeatureSeams.FAILURE_CLASSIFIER, SeamKind.Ordered),
		(FeatureSeams.ACTOR_PROVIDER, SeamKind.Exclusive),
		(FeatureSeams.TEMPLATE_ENGINE, SeamKind.ExclusivePerKey),
	];

	/// <summary>Gets the rows of the theory that pins the kinds.</summary>
	/// <returns>One row for each well-known seam.</returns>
	public static TheoryData<string, SeamKind> Kinds()
	{
		TheoryData<string, SeamKind> rows = new();
		foreach ((string seam, SeamKind kind) in _kinds)
		{
			rows.Add(seam, kind);
		}

		return rows;
	}

	/// <summary>
	/// Verifies that every well-known seam id is a valid feature name, that no two ids are the same ignoring case, and that each has a kind.
	/// </summary>
	[Fact]
	public void EverySeamId_IsAValidName_IsUnique_AndHasAKind()
	{
		// Arrange
		List<string> seams = Seams();

		// Act and Assert
		Assert.NotEmpty(seams);
		Assert.All(seams, static seam => Assert.True(FeatureNames.IsValidName(seam), seam));
		Assert.Equal(seams.Count, seams.Distinct(StringComparer.OrdinalIgnoreCase).Count());
		Assert.All(seams, static seam => Assert.NotNull(FeatureSeams.KindOf(seam)));
	}

	/// <summary>
	/// Verifies the kind of each well-known seam: the verb convention is checked against these kinds, so a change is a decision.
	/// </summary>
	/// <param name="seam">The seam id.</param>
	/// <param name="expected">The kind.</param>
	[Theory]
	[MemberData(nameof(Kinds))]
	public void KindOf_ForAWellKnownSeam_ReturnsItsKind(string seam, SeamKind expected)
	{
		// Act
		SeamKind? kind = FeatureSeams.KindOf(seam);

		// Assert
		Assert.Equal(expected, kind);
	}

	/// <summary>
	/// Verifies that the table above covers every constant, so that a new seam id cannot be added without its kind being pinned.
	/// </summary>
	[Fact]
	public void TheKindsPinnedByTheTests_CoverEveryConstant()
	{
		// Act
		List<string> pinned = [.. _kinds.Select(static entry => entry.Seam)];

		// Assert
		Assert.Equal([.. Seams().Order(StringComparer.Ordinal)], [.. pinned.Order(StringComparer.Ordinal)]);
	}

	/// <summary>
	/// Verifies, with literals, that the template engine seam has the id that packages write and is exclusive for each key, so that two engines that read different formats are both in force and an engine that is selected again replaces
	/// the one of its own format.
	/// </summary>
	[Fact]
	public void TemplateEngineSeam_HasItsIdAndIsExclusivePerKey()
	{
		// Act
		SeamKind? kind = FeatureSeams.KindOf("template-engine");

		// Assert
		Assert.Equal("template-engine", FeatureSeams.TEMPLATE_ENGINE);
		Assert.Equal(SeamKind.ExclusivePerKey, kind);
	}

	/// <summary>
	/// Verifies that the kind is found whatever the case of the seam id, as the catalog compares seams ignoring case.
	/// </summary>
	[Fact]
	public void KindOf_IgnoresTheCaseOfTheSeam()
	{
		// Act
		SeamKind? kind = FeatureSeams.KindOf("SESSION-PROTOCOL");

		// Assert
		Assert.Equal(SeamKind.ExclusivePerKey, kind);
	}

	/// <summary>
	/// Verifies that a seam id that a package invented has no kind: the catalog then treats its items as additive.
	/// </summary>
	[Fact]
	public void KindOf_ForASeamNobodyKnows_ReturnsNull()
	{
		// Act
		SeamKind? kind = FeatureSeams.KindOf("contoso-widgets");

		// Assert
		Assert.Null(kind);
	}

	/// <summary>
	/// Verifies that a blank or missing seam id is refused.
	/// </summary>
	[Fact]
	public void KindOf_WithABlankSeam_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureSeams.KindOf(null!));
		_ = Assert.Throws<ArgumentException>(static () => FeatureSeams.KindOf(" "));
	}
}
