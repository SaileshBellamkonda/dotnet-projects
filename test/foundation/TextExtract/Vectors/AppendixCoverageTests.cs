// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Vectors;

/// <summary>
/// Checks that every semantic test vector of Appendix D (D.1 to D.43) and every run-time vector of Appendix E that this part of the
/// suite covers has a test whose name carries the vector id, so that no vector is silently forgotten.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AppendixCoverageTests
{
	private const int LAST_D_VECTOR = 43;

	private static readonly string[] RUNTIME_VECTORS =
	[
		"ETX1001a",
		"ETX1001b",
		"ETX1001c",
		"ETX1002a",
		"ETX1002b",
		"ETX1002c",
		"ETX1002d",
		"ETX1003",
		"ETX1004a",
		"ETX1004b",
		"ETX1005",
		"ETX1010",
		"EScreen1",
		"EScreen2",
		"EBom2",
	];

	private static List<string> TestNames()
	{
		List<string> names = [];
		foreach (Type type in typeof(AppendixCoverageTests).Assembly.GetTypes())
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

	/// <summary>The ids D.1 to D.43.</summary>
	public static TheoryData<int> DVectorNumbers
	{
		get
		{
			TheoryData<int> data = [];
			for (int i = 1; i <= LAST_D_VECTOR; i++)
			{
				data.Add(i);
			}

			return data;
		}
	}

	/// <summary>Every vector D.1 to D.43 has a test with its id in the name.</summary>
	/// <param name="number">The number of the vector.</param>
	[Theory]
	[MemberData(nameof(DVectorNumbers))]
	public void AppendixD_Vector_HasATestNamedAfterIt(int number)
	{
		// Arrange
		string marker = "_D" + number.ToString(CultureInfo.InvariantCulture) + "_";

		// Act
		int count = TestNames().Count(name => name.Contains(marker, StringComparison.Ordinal));

		// Assert
		Assert.True(count >= 1, "No test carries the id D." + number.ToString(CultureInfo.InvariantCulture) + ".");
	}

	/// <summary>Every run-time vector of Appendix E that belongs to extraction has a test with its id in the name.</summary>
	/// <param name="id">The id of the vector, without dots and dashes.</param>
	[Theory]
	[MemberData(nameof(RuntimeVectorIds))]
	public void AppendixE_RuntimeVector_HasATestNamedAfterIt(string id)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(id);
		string marker = "_" + id + "_";

		// Act
		int count = TestNames().Count(name => name.Contains(marker, StringComparison.Ordinal));

		// Assert
		Assert.True(count >= 1, "No test carries the id " + id + ".");
	}

	/// <summary>The ids of the run-time vectors.</summary>
	public static TheoryData<string> RuntimeVectorIds
	{
		get
		{
			TheoryData<string> data = [];
			foreach (string id in RUNTIME_VECTORS)
			{
				data.Add(id);
			}

			return data;
		}
	}
}
