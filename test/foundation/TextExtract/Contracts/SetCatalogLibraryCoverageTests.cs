// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Contracts;

/// <summary>
/// Checks that every vector of Appendix E for template sets, catalogs, the library and names has a test whose name carries the id of
/// the vector (without dots and dashes, so <c>E.TX2002.b</c> is <c>ETX2002b</c> and <c>E.SETRUN-1</c> is <c>ESetrun1</c>), so that no
/// vector is silently forgotten. The ids are those of sections E.4 and E.5, the catalog vectors that reuse a code of the template
/// reader, and E.NAMES-1.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SetCatalogLibraryCoverageTests
{
	private static readonly string[] VECTORS =
	[
		"ETX2001",
		"ETX2002",
		"ETX2002b",
		"ETX2002c",
		"ETX2002d",
		"ETX2002e",
		"ETX2003",
		"ETX2004",
		"ESetrun1",
		"ESetrun2",
		"ESetrun3",
		"ESetrun4",
		"ESetrun5",
		"ETX2010a",
		"ETX2010b",
		"ETX2011",
		"ETX2012a",
		"ETX2012b",
		"ETX2012c",
		"ETX2012d",
		"ETX2013",
		"ETX2016",
		"ETX0004cat",
		"ETX0009cat",
		"ETX2014",
		"ETX2015",
		"ELibrary1",
		"ELibrary2",
		"ELibrary3",
		"ELibrary4",
		"ENames1",
	];

	/// <summary>The ids of the vectors that this part of the suite covers.</summary>
	public static TheoryData<string> VectorIds
	{
		get
		{
			TheoryData<string> data = [];
			foreach (string id in VECTORS)
			{
				data.Add(id);
			}

			return data;
		}
	}

	private static List<string> TestNames()
	{
		List<string> names = [];
		foreach (Type type in typeof(SetCatalogLibraryCoverageTests).Assembly.GetTypes())
		{
			if (!type.IsPublic || type.Namespace is null || !type.Namespace.StartsWith("GoldBull.TextExtract", StringComparison.Ordinal))
			{
				continue;
			}

			foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
			{
				if (method.GetCustomAttributes(typeof(FactAttribute), true).Length > 0)
				{
					names.Add(method.Name);
				}
			}
		}

		return names;
	}

	/// <summary>Every vector has a test with its id in the name.</summary>
	/// <param name="id">The id of the vector, without dots and dashes.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void AppendixE_Vector_HasATestNamedAfterIt(string id)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(id);
		string marker = "_" + id + "_";

		// Act
		int count = TestNames().Count(name => name.Contains(marker, StringComparison.Ordinal));

		// Assert
		Assert.True(count >= 1, "No test carries the id " + id + ".");
	}

	/// <summary>The list of ids has no duplicate, so that a count of vectors can be trusted.</summary>
	[Fact]
	public void VectorIds_HaveNoDuplicate()
	{
		// Act & Assert
		Assert.Equal(VECTORS.Length, VECTORS.Distinct(StringComparer.Ordinal).Count());
	}
}
