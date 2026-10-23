// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the validation of the terminal type and size of a platform: <see cref="TerminalSpec.TermType"/>, <see cref="TerminalSpec.PtyColumns"/> and <see cref="TerminalSpec.PtyRows"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerminalSpecTerminalTypeTests
{
	private static List<PlatformViolation> Validate(TerminalSpec spec)
	{
		List<PlatformViolation> violations = [];
		spec.Validate("Terminal", violations);
		return violations;
	}

	/// <summary>
	/// Verifies that the defaults pass the validation.
	/// </summary>
	[Fact]
	public void Validate_WithTheDefaultTerminal_FindsNoProblem()
	{
		// Act
		List<PlatformViolation> violations = Validate(new TerminalSpec());

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies the range of the column count: from one to the largest value a terminal protocol carries.
	/// </summary>
	/// <param name="columns">The column count.</param>
	/// <param name="valid">Whether the count is accepted.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(-1, false)]
	[InlineData(1, true)]
	[InlineData(65535, true)]
	[InlineData(65536, false)]
	public void Validate_WithAColumnCount_AcceptsOnlyTheSupportedRange(int columns, bool valid)
	{
		// Act
		List<PlatformViolation> violations = Validate(new TerminalSpec { PtyColumns = columns });

		// Assert
		if (valid)
		{
			Assert.Empty(violations);
		}
		else
		{
			Assert.Equal("Terminal.PtyColumns", Assert.Single(violations).Path);
		}
	}

	/// <summary>
	/// Verifies the range of the row count.
	/// </summary>
	/// <param name="rows">The row count.</param>
	/// <param name="valid">Whether the count is accepted.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(-1, false)]
	[InlineData(1, true)]
	[InlineData(65535, true)]
	[InlineData(65536, false)]
	public void Validate_WithARowCount_AcceptsOnlyTheSupportedRange(int rows, bool valid)
	{
		// Act
		List<PlatformViolation> violations = Validate(new TerminalSpec { PtyRows = rows });

		// Assert
		if (valid)
		{
			Assert.Empty(violations);
		}
		else
		{
			Assert.Equal("Terminal.PtyRows", Assert.Single(violations).Path);
		}
	}

	/// <summary>
	/// Verifies that a terminal type must not be empty and must not contain white space.
	/// </summary>
	/// <param name="termType">The terminal type.</param>
	/// <param name="valid">Whether the type is accepted.</param>
	[Theory]
	[InlineData("", false)]
	[InlineData(" ", false)]
	[InlineData("my term", false)]
	[InlineData("xterm", true)]
	[InlineData("vt100", true)]
	public void Validate_WithATerminalType_RejectsEmptyAndSpacedNames(string termType, bool valid)
	{
		// Act
		List<PlatformViolation> violations = Validate(new TerminalSpec { TermType = termType });

		// Assert
		if (valid)
		{
			Assert.Empty(violations);
		}
		else
		{
			Assert.Equal("Terminal.TermType", Assert.Single(violations).Path);
		}
	}
}
