// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the three terminal settings of <see cref="DeviceTransportRequest"/>: their defaults, the constants that name them, and the validation of one setting at a time.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceTransportRequestTerminalTests
{
	private static DeviceTransportRequest Request(string? terminalType = null, int? columns = null, int? rows = null) =>
		new()
		{
			Host = "device.example",
			Port = 22,
			DeviceType = "linux",
			TerminalType = terminalType ?? DeviceTransportRequest.DEFAULT_TERMINAL_TYPE,
			TerminalColumns = columns ?? DeviceTransportRequest.DEFAULT_TERMINAL_COLUMNS,
			TerminalRows = rows ?? DeviceTransportRequest.DEFAULT_TERMINAL_ROWS,
		};

	/// <summary>
	/// Verifies that a request which sets no terminal settings carries the documented defaults, that the public constants hold the same values, and that the descriptor side defaults to the same three values.
	/// </summary>
	[Fact]
	public void New_WithoutTerminalSettings_CarriesTheDocumentedDefaults()
	{
		// Act
		DeviceTransportRequest request = new() { Host = "device.example", Port = 22, DeviceType = "linux" };
		TerminalSpec descriptorSide = new();

		// Assert
		Assert.Equal("vt100", request.TerminalType);
		Assert.Equal(511, request.TerminalColumns);
		Assert.Equal(1000, request.TerminalRows);
		Assert.Equal(DeviceTransportRequest.DEFAULT_TERMINAL_TYPE, request.TerminalType);
		Assert.Equal(DeviceTransportRequest.DEFAULT_TERMINAL_COLUMNS, request.TerminalColumns);
		Assert.Equal(DeviceTransportRequest.DEFAULT_TERMINAL_ROWS, request.TerminalRows);
		Assert.Equal(DeviceTransportRequest.DEFAULT_TERMINAL_TYPE, descriptorSide.TermType);
		Assert.Equal(DeviceTransportRequest.DEFAULT_TERMINAL_COLUMNS, descriptorSide.PtyColumns);
		Assert.Equal(DeviceTransportRequest.DEFAULT_TERMINAL_ROWS, descriptorSide.PtyRows);
		Assert.Empty(request.Validate());
	}

	/// <summary>
	/// Verifies that a terminal type which is missing, empty or only white space is one problem that starts with the name of the setting and leaves the other settings clean.
	/// </summary>
	/// <param name="terminalType">The terminal type.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("\t")]
	public void Validate_WithAnEmptyTerminalType_ReportsOneProblemForIt(string? terminalType)
	{
		// Arrange
		DeviceTransportRequest request = new() { Host = "device.example", Port = 22, DeviceType = "linux", TerminalType = terminalType! };

		// Act
		IReadOnlyList<string> problems = request.Validate();

		// Assert
		string problem = Assert.Single(problems);
		Assert.StartsWith(nameof(DeviceTransportRequest.TerminalType), problem, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a column count below one is one problem that starts with the name of the setting.
	/// </summary>
	/// <param name="columns">The column count.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Validate_WithTooFewTerminalColumns_ReportsOneProblemForThem(int columns)
	{
		// Act
		IReadOnlyList<string> problems = Request(columns: columns).Validate();

		// Assert
		string problem = Assert.Single(problems);
		Assert.StartsWith(nameof(DeviceTransportRequest.TerminalColumns), problem, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a row count below one is one problem that starts with the name of the setting.
	/// </summary>
	/// <param name="rows">The row count.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Validate_WithTooFewTerminalRows_ReportsOneProblemForThem(int rows)
	{
		// Act
		IReadOnlyList<string> problems = Request(rows: rows).Validate();

		// Assert
		string problem = Assert.Single(problems);
		Assert.StartsWith(nameof(DeviceTransportRequest.TerminalRows), problem, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the smallest size, the largest size a terminal protocol can carry and one beyond it are all accepted by the request.
	/// </summary>
	/// <param name="size">The column and row count.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(65535)]
	[InlineData(65536)]
	public void Validate_WithTheEdgeSizes_FindsNoProblem(int size)
	{
		// Act
		IReadOnlyList<string> problems = Request(columns: size, rows: size).Validate();

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that other terminal types are accepted.
	/// </summary>
	/// <param name="terminalType">The terminal type.</param>
	[Theory]
	[InlineData("xterm")]
	[InlineData("ansi")]
	[InlineData("vt100")]
	public void Validate_WithAUsableTerminalType_FindsNoProblem(string terminalType)
	{
		// Act
		IReadOnlyList<string> problems = Request(terminalType: terminalType).Validate();

		// Assert
		Assert.Empty(problems);
	}
}
