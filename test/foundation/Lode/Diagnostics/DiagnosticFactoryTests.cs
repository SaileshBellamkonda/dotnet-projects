// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Diagnostics;

/// <summary>
/// Tests of <see cref="DiagnosticFactory"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DiagnosticFactoryTests
{
	/// <summary>Text from the document is cut to 64 code units.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-007")]
	public void Create_ShouldCutALongPlaceholder()
	{
		// Act
		LodeDiagnostic diagnostic = DiagnosticFactory.Create(DiagnosticCodes.GBLD0302, 2, 1, 5, "a: 2", "doc.lode", new string('k', 100));

		// Assert
		Assert.Equal("duplicate key " + new string('k', 64) + "...", diagnostic.Message);
		Assert.Equal((LodeDiagnosticSeverity.Error, 2, 1, 5, "a: 2", "doc.lode"),
			(diagnostic.Severity, diagnostic.Line, diagnostic.Column, diagnostic.ByteOffset, diagnostic.Excerpt, diagnostic.Source));
	}

	/// <summary>Text shown to a person cannot reorder or move the text around it.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-006")]
	public void Clean_ShouldReplaceControlAndBidiCharacters()
	{
		// Act
		string cleaned = DiagnosticFactory.Clean("^\t\u202e", 80);

		// Assert
		Assert.Equal("^??", cleaned);
	}

	/// <summary>The Unicode line and paragraph separators break a line as much as a control character does.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-006")]
	public void Clean_ShouldReplaceLineAndParagraphSeparators()
	{
		// Act
		string cleaned = DiagnosticFactory.Clean("a\u2028b\u2029", 80);

		// Assert
		Assert.Equal("a?b?", cleaned);
	}

	/// <summary>A cut never leaves half a character.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-005")]
	public void Clean_ShouldNotSplitASurrogatePair()
	{
		// Act
		string cleaned = DiagnosticFactory.Clean("ab\U0001f600", 3);

		// Assert
		Assert.Equal("ab", cleaned);
	}
}
