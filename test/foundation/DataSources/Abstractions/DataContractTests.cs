// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>The cases of the data source contract: cell values, queries, results and row links.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DataContractTests
{
	private static readonly DateTimeOffset _now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
	private static readonly DataField _column = new() { Name = "count", Title = "Count", Type = DataValueType.Integer, Role = DataFieldRole.Measure };

	/// <summary>The contract assembly depends on the base class library only.</summary>
	[Fact]
	[Trait("Case", "TC-DATA-001")]
	public void ContractAssembly_ReferencesTheBaseClassLibraryOnly()
		=> Assert.All(
			typeof(IDataSource).Assembly.GetReferencedAssemblies(),
			static reference => Assert.StartsWith("System.", reference.Name, StringComparison.Ordinal));

	/// <summary>Every kind of value reports its kind and gives back what it was made from.</summary>
	[Fact]
	[Trait("Case", "TC-DATA-002")]
	public void Value_OfEachKind_ReturnsWhatWasGiven()
	{
		Assert.Equal(DataValueType.Empty, DataValue.Empty.Type);
		Assert.Equal(DataValueType.Text, DataValue.FromText("a").Type);
		Assert.Equal("a", DataValue.FromText("a").GetText());
		Assert.Equal(DataValueType.Integer, DataValue.FromInteger(long.MaxValue).Type);
		Assert.Equal(long.MaxValue, DataValue.FromInteger(long.MaxValue).GetInteger());
		Assert.Equal(DataValueType.Number, DataValue.FromNumber(1.5).Type);
		Assert.Equal(1.5, DataValue.FromNumber(1.5).GetNumber());
		Assert.Equal(DataValueType.Boolean, DataValue.FromBoolean(true).Type);
		Assert.True(DataValue.FromBoolean(true).GetBoolean());
		Assert.Equal(DataValueType.Instant, DataValue.FromInstant(_now).Type);
		Assert.Equal(_now, DataValue.FromInstant(_now).GetInstant());
		Assert.Equal(DataValueType.Duration, DataValue.FromDuration(TimeSpan.FromHours(1)).Type);
		Assert.Equal(TimeSpan.FromHours(1), DataValue.FromDuration(TimeSpan.FromHours(1)).GetDuration());
	}

	/// <summary>Reading a value as another kind fails instead of converting it.</summary>
	[Fact]
	[Trait("Case", "TC-DATA-003")]
	public void Value_ReadAsAnotherKind_Throws()
		=> Assert.Throws<InvalidOperationException>(static () => DataValue.FromText("1").GetInteger());

	/// <summary>Equality follows kind and content.</summary>
	[Fact]
	[Trait("Case", "TC-DATA-004")]
	public void Values_CompareByKindAndContent()
	{
		Assert.Equal(DataValue.FromText("1"), DataValue.FromText("1"));
		Assert.NotEqual(DataValue.FromText("1"), DataValue.FromInteger(1));
		Assert.NotEqual(DataValue.FromInteger(1), DataValue.FromNumber(1));
		Assert.NotEqual(DataValue.FromText("1"), DataValue.FromText("2"));
	}

	/// <summary>A cell holds no value that has no JSON or chart form.</summary>
	/// <param name="value">The refused number.</param>
	[Theory]
	[Trait("Case", "TC-DATA-005")]
	[InlineData(double.NaN)]
	[InlineData(double.PositiveInfinity)]
	[InlineData(double.NegativeInfinity)]
	public void Value_FromANonFiniteNumber_Throws(double value)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => DataValue.FromNumber(value));

	/// <summary>A filter is a field, an operator and texts, so nothing can nest.</summary>
	[Fact]
	[Trait("Case", "TC-DATA-006")]
	public void Filter_HoldsNoOtherFilterAndNoExpression()
	{
		Assert.Equal(
			[typeof(string), typeof(DataFilterOperator), typeof(IReadOnlyList<string>)],
			typeof(DataFilter).GetProperties().Select(static property => property.PropertyType));
		Assert.Equal(typeof(IReadOnlyList<DataFilter>), typeof(DataQuery).GetProperty(nameof(DataQuery.Filters))!.PropertyType);
	}

	/// <summary>A range has a positive length.</summary>
	/// <param name="minutes">Where the end lies after the start.</param>
	[Theory]
	[Trait("Case", "TC-DATA-007")]
	[InlineData(0)]
	[InlineData(-1)]
	public void TimeRange_EndingNotAfterItsStart_Throws(int minutes)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => new DataTimeRange(_now, _now.AddMinutes(minutes)));

	/// <summary>A link relative to the application's base address is kept.</summary>
	/// <param name="link">The link.</param>
	[Theory]
	[Trait("Case", "TC-DATA-008")]
	[InlineData(null)]
	[InlineData("workflows/a%20b")]
	[InlineData("workflows?status=Failed")]
	[InlineData("workflows/a#history")]
	[InlineData("workflows?time=10:30")]
	public void Row_WithARelativeLink_KeepsIt(string? link)
		=> Assert.Equal(link, new DataRow([], link).Link);

	/// <summary>A link that could leave the application, or run script, is refused.</summary>
	/// <param name="link">The link.</param>
	[Theory]
	[Trait("Case", "TC-DATA-009")]
	[InlineData("")]
	[InlineData(" workflows")]
	[InlineData("https://example.org/")]
	[InlineData("javascript:alert(1)")]
	[InlineData("java\tscript:alert(1)")]
	[InlineData("\u0001javascript:alert(1)")]
	[InlineData("//example.org/x")]
	[InlineData("/workflows")]
	[InlineData("\\\\example.org")]
	[InlineData("workflows\\a")]
	public void Row_WithAForeignLink_Throws(string link)
		=> Assert.Throws<ArgumentException>(() => new DataRow([], link));

	/// <summary>A failed read carries nothing.</summary>
	/// <param name="status">The status.</param>
	[Theory]
	[Trait("Case", "TC-DATA-010")]
	[InlineData(DataStatus.Forbidden)]
	[InlineData(DataStatus.NotFound)]
	[InlineData(DataStatus.Unavailable)]
	[InlineData(DataStatus.SignInRequired)]
	[InlineData(DataStatus.Throttled)]
	[InlineData(DataStatus.Failed)]
	public void FailedResult_HasNoColumnsAndNoRows(DataStatus status)
	{
		DataResult result = DataResult.Failure(status, _now);

		Assert.Equal(status, result.Status);
		Assert.Empty(result.Columns);
		Assert.Empty(result.Rows);
	}

	/// <summary>A failure cannot claim to have succeeded.</summary>
	[Fact]
	[Trait("Case", "TC-DATA-011")]
	public void Failure_WithTheStatusOk_Throws()
		=> Assert.Throws<ArgumentOutOfRangeException>(static () => DataResult.Failure(DataStatus.Ok, _now));

	/// <summary>Every row has one value per column.</summary>
	[Fact]
	[Trait("Case", "TC-DATA-012")]
	public void Success_WithARowOfAnotherWidth_Throws()
		=> Assert.Throws<ArgumentException>(static () => DataResult.Success([_column], [new DataRow([])], _now));
}
