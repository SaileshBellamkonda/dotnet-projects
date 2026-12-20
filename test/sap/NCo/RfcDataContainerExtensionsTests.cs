// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Tests of <see cref="RfcDataContainerExtensions"/> over functions that are built in memory, without an SAP system.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(MetadataCollection.NAME)]
public sealed class RfcDataContainerExtensionsTests
{
	/// <summary>The bytes of the <c>RAW</c> field.</summary>
	private static readonly byte[] _rawBytes = [1, 2, 255];

	/// <summary>Rows that name no field.</summary>
	private static readonly string[] _simpleRows = ["text"];

	/// <summary>
	/// Verifies that scalar, structure and table values come back as they were set.
	/// </summary>
	[Fact]
	public void SetValuesThenGetValues_RoundTripsScalarsStructuresAndTables()
	{
		// Arrange
		IRfcFunction function = CreateFunction();
		Request request = new()
		{
			Text = "hello",
			Count = -5,
			Header = new Line { Day = new DateOnly(2026, 1, 31), At = new TimeOnly(14, 30, 15), Amount = -12.50m, Active = true, Raw = _rawBytes },
			Lines = [new Line { Day = new DateOnly(2026, 2, 1) }, new Line { Amount = 7m }],
			Unknown = null,
		};

		// Act
		function.SetValues(request);
		Request response = function.GetValues<Request>();

		// Assert
		Assert.Equal("hello", response.Text);
		Assert.Equal(-5, response.Count);
		Assert.Equal(new DateOnly(2026, 1, 31), response.Header!.Day);
		Assert.Equal(new TimeOnly(14, 30, 15), response.Header.At);
		Assert.Equal(-12.50m, response.Header.Amount);
		Assert.True(response.Header.Active);
		Assert.Equal(_rawBytes, response.Header.Raw!);
		Assert.Equal(2, response.Lines!.Count);
		Assert.Equal(new DateOnly(2026, 2, 1), response.Lines[0].Day);
		Assert.Null(response.Lines[1].Day);
		Assert.Equal(7m, response.Lines[1].Amount);
	}

	/// <summary>
	/// Verifies that a <see cref="DateTime"/> is written as the date or the time of its field, and that a table can be read into an array.
	/// </summary>
	[Fact]
	public void SetValues_WritesADateTimeForTheTypeOfTheField()
	{
		// Arrange
		IRfcFunction function = CreateFunction();
		DateTime moment = new(2026, 3, 4, 5, 6, 7);

		// Act
		function.SetValues(new { Lines = new[] { new { Dats = moment, Tims = moment } } });
		ArrayResponse response = function.GetValues<ArrayResponse>();

		// Assert
		Line line = Assert.Single(response.Lines!);
		Assert.Equal(new DateOnly(2026, 3, 4), line.Day);
		Assert.Equal(new TimeOnly(5, 6, 7), line.At);
	}

	/// <summary>
	/// Verifies that a property without a value is not set and that an initial date reads as no date.
	/// </summary>
	[Fact]
	public void GetValues_OfAnUntouchedFunction_HasNoDateAndAnEmptyTable()
	{
		Request response = CreateFunction().GetValues<Request>();

		Assert.Null(response.Header!.Day);
		Assert.Empty(response.Lines!);
		Assert.Equal("untouched", response.Unknown);
	}

	/// <summary>
	/// Verifies that a property that matches no parameter is reported when it is set.
	/// </summary>
	[Fact]
	public void SetValues_OnAPropertyWithoutAParameter_Throws()
	{
		IRfcFunction function = CreateFunction();

		Assert.Throws<RfcInvalidParameterException>(() => function.SetValues(new { Nope = 1 }));
	}

	/// <summary>
	/// Verifies that a table cannot be set from simple values or read into a collection that is not a list.
	/// </summary>
	[Fact]
	public void Tables_OnAnUnsupportedType_Throw()
	{
		IRfcFunction function = CreateFunction();

		Assert.Throws<NotSupportedException>(() => function.SetValues(new { Lines = _simpleRows }));
		Assert.Throws<NotSupportedException>(() => function.GetValues<SetResponse>());
	}

	/// <summary>Creates a function with a text, a number, a structure and a table parameter.</summary>
	/// <returns>The function.</returns>
	private static IRfcFunction CreateFunction()
	{
		RfcStructureMetadata line = new("ZLINE");
		line.AddField(new RfcFieldMetadata("DATS", RfcDataType.DATE, 8, 0, 16, 0));
		line.AddField(new RfcFieldMetadata("TIMS", RfcDataType.TIME, 6, 8, 12, 16));
		line.AddField(new RfcFieldMetadata("AMOUNT", RfcDataType.BCD, 8, 14, 8, 28, 2));
		line.AddField(new RfcFieldMetadata("FLAG", RfcDataType.CHAR, 1, 22, 2, 36));
		line.AddField(new RfcFieldMetadata("RAW", RfcDataType.BYTE, 3, 23, 3, 38));
		line.Lock();

		RfcTableMetadata lines = new("ZLINES", line);
		lines.Lock();

		RfcFunctionMetadata function = new("Z_DEMO");
		function.AddParameter(new RfcParameterMetadata("TEXT", RfcDataType.CHAR, 20, RfcDirection.CHANGING, true));
		function.AddParameter(new RfcParameterMetadata("COUNT", RfcDataType.INT4, RfcDirection.CHANGING, true));
		function.AddParameter(new RfcParameterMetadata("HEADER", line, RfcDirection.CHANGING, true));
		function.AddParameter(new RfcParameterMetadata("LINES", lines, RfcDirection.TABLES, true));
		return function.CreateFunction();
	}

	private sealed class Line
	{
		[RefName("DATS")]
		public DateOnly? Day { get; set; }

		[RefName("TIMS")]
		public TimeOnly? At { get; set; }

		public decimal Amount { get; set; }

		[RefName("FLAG")]
		public bool Active { get; set; }

		public byte[]? Raw { get; set; }
	}

	private sealed class Request
	{
		public string? Text { get; set; }

		public int Count { get; set; }

		public Line? Header { get; set; }

		public IReadOnlyList<Line>? Lines { get; set; }

		public string? Unknown { get; set; } = "untouched";
	}

	private sealed class ArrayResponse
	{
		public Line[]? Lines { get; set; }
	}

	private sealed class SetResponse
	{
		public HashSet<Line>? Lines { get; set; }
	}
}
