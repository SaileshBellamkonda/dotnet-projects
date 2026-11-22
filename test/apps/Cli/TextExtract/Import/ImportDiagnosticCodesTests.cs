// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Tests of the catalogue of the importer's diagnostic codes: each constant holds its own identifier, every code has a unique name,
/// the names are looked up as the engine catalogue does it, and the range belongs to the importer alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ImportDiagnosticCodesTests
{
	/// <summary>Codes without a name: the numbers around the assigned ones, the unassigned numbers, other ranges and texts that are no code.</summary>
	public static TheoryData<string> UnknownCodes => new()
	{
		"TX3001",
		"TX3009",
		"TX3017",
		"TX3027",
		"TX3030",
		"TX3049",
		"TX3053",
		"TX3100",
		"TX3107",
		"TX3999",
		"TX0001",
		"TX2016",
		"TX9999",
		"tx3002",
		" TX3002",
		"TX3002 ",
		"TX302",
		"ValueAfterState",
		string.Empty,
	};

	private static IEnumerable<FieldInfo> CodeFields()
	{
		return typeof(ImportDiagnosticCodes).GetFields(BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(static field => field.IsLiteral);
	}

	/// <summary>An unknown or unassigned code has no name, and asking is not an error.</summary>
	/// <param name="code">The text.</param>
	[Theory]
	[MemberData(nameof(UnknownCodes))]
	public void GetName_UnknownCode_ReturnsNull(string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);

		// Act
		string? name = ImportDiagnosticCodes.GetName(code);

		// Assert
		Assert.Null(name);
	}

	/// <summary>A null code is an <see cref="ArgumentNullException"/>.</summary>
	[Fact]
	public void GetName_NullCode_ThrowsArgumentNullException()
	{
		// Arrange & Act & Assert
		Assert.Throws<ArgumentNullException>(static () => ImportDiagnosticCodes.GetName(null!));
	}

	/// <summary>Every constant holds its own identifier as its value, in the range of the importer, and has a name.</summary>
	[Fact]
	public void Constants_AllCodes_HoldTheirOwnIdentifierAndHaveAName()
	{
		// Act
		FieldInfo[] fields = [.. CodeFields()];

		// Assert
		Assert.Equal(32, fields.Length);
		Assert.All(fields, static field =>
		{
			Assert.Equal(typeof(string), field.FieldType);
			Assert.Equal(field.Name, field.GetRawConstantValue());
			Assert.Matches("^TX3[0-9]{3}$", field.Name);
			Assert.False(string.IsNullOrEmpty(ImportDiagnosticCodes.GetName(field.Name)), field.Name + " has no name.");
		});
	}

	/// <summary>The names of the importer's codes are unique among themselves and unknown to the engine catalogue, so no number is used twice.</summary>
	[Fact]
	public void GetName_AllCodes_AreUniqueAndUnknownToTheEngineCatalogue()
	{
		// Act
		string[] codes = [.. CodeFields().Select(static field => (string)field.GetRawConstantValue()!)];
		string[] names = [.. codes.Select(static code => ImportDiagnosticCodes.GetName(code) ?? string.Empty)];

		// Assert
		Assert.NotEmpty(codes);
		Assert.DoesNotContain(string.Empty, names);
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.All(codes, static code => Assert.Null(DiagnosticCodes.GetName(code)));
	}

	/// <summary>The numbers that are intentionally unassigned have no constant.</summary>
	[Fact]
	public void Constants_UnassignedNumbers_HaveNoConstant()
	{
		// Act & Assert
		Assert.Null(typeof(ImportDiagnosticCodes).GetField("TX3001", BindingFlags.NonPublic | BindingFlags.Static));
		Assert.Null(typeof(ImportDiagnosticCodes).GetField("TX3027", BindingFlags.NonPublic | BindingFlags.Static));
	}
}
