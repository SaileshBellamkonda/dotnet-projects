// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data.Common;

using Newtonsoft.Json.Linq;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Tests of the parameter values the database activities hand to the provider, observed through a capturing provider.
/// </summary>
/// <remarks>
/// The activity binder gives a date-shaped string to an <see langword="object"/> parameter as a string, so the activities restore the
/// <see cref="DateTime"/> that the framework used to deliver. These tests pin that contract at the provider boundary.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseActivitiesParameterTests
{
	private const string OFFSET_DATE = "2026-01-01T10:00:00+05:30";

	private static readonly DateTime _offsetDateAsUtc = new(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc);

	/// <summary>
	/// Verifies that a date-shaped string reaches a non-query command as a UTC <see cref="DateTime"/> of the same instant.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteNonQueryV2Async_WithADateShapedString_HandsTheProviderAUtcDateTime()
	{
		// Arrange
		using DatabaseTestHost host = new();

		// Act
		await host.Activities.ExecuteNonQueryV2Async("UPDATE t SET a = 1 WHERE d >= @since", new() { ["since"] = OFFSET_DATE });

		// Assert
		DateTime value = Assert.IsType<DateTime>(host.Command.Parameter("since").Value);
		Assert.Equal(DateTimeKind.Utc, value.Kind);
		Assert.Equal(_offsetDateAsUtc, value);
	}

	/// <summary>
	/// Verifies that a date-shaped string reaches a scalar command as a UTC <see cref="DateTime"/> too.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteScalarV2Async_WithADateShapedString_HandsTheProviderAUtcDateTime()
	{
		// Arrange
		using DatabaseTestHost host = new();

		// Act
		await host.Activities.ExecuteScalarV2Async("SELECT count(*) FROM t WHERE d >= @since", new() { ["since"] = OFFSET_DATE });

		// Assert
		DateTime value = Assert.IsType<DateTime>(host.Command.Parameter("since").Value);
		Assert.Equal(DateTimeKind.Utc, value.Kind);
		Assert.Equal(_offsetDateAsUtc, value);
	}

	/// <summary>
	/// Verifies that an array of date-shaped strings reaches the provider as a <see cref="List{T}"/> of <see cref="DateTime"/>.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteNonQueryV2Async_WithAnArrayOfDateShapedStrings_HandsTheProviderAListOfUtcDateTimes()
	{
		// Arrange
		using DatabaseTestHost host = new();
		JArray dates = [OFFSET_DATE, "2026-02-03T00:00:00Z"];

		// Act
		await host.Activities.ExecuteNonQueryV2Async("DELETE FROM t WHERE d = ANY(@days)", new() { ["days"] = dates });

		// Assert
		List<DateTime> value = Assert.IsType<List<DateTime>>(host.Command.Parameter("days").Value);
		Assert.Equal([_offsetDateAsUtc, new DateTime(2026, 2, 3, 0, 0, 0, DateTimeKind.Utc)], value);
		Assert.All(value, static date => Assert.Equal(DateTimeKind.Utc, date.Kind));
	}

	/// <summary>
	/// Verifies that values that are not date-shaped keep their type: text, numbers and booleans.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteNonQueryV2Async_WithOrdinaryValues_KeepsTheirTypes()
	{
		// Arrange
		using DatabaseTestHost host = new();

		// Act
		await host.Activities.ExecuteNonQueryV2Async(
			"UPDATE t SET a = @text",
			new() { ["text"] = "Active", ["number"] = 42L, ["flag"] = true, ["nothing"] = null });

		// Assert
		CapturingDbCommand command = host.Command;
		Assert.Equal("Active", command.Parameter("text").Value);
		Assert.Equal(42L, command.Parameter("number").Value);
		Assert.Equal(true, command.Parameter("flag").Value);
		Assert.Equal(DBNull.Value, command.Parameter("nothing").Value);
	}

	/// <summary>
	/// Verifies that with date parsing off a date-shaped string reaches the provider unchanged.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteNonQueryV2Async_WithDateParsingOff_HandsTheProviderTheString()
	{
		// Arrange
		using DatabaseTestHost host = new(options => options.ParseDateParameters = false);

		// Act
		await host.Activities.ExecuteNonQueryV2Async("UPDATE t SET a = 1 WHERE d >= CAST(@since AS timestamptz)", new() { ["since"] = OFFSET_DATE });

		// Assert
		Assert.Equal(OFFSET_DATE, Assert.IsType<string>(host.Command.Parameter("since").Value));
	}

	/// <summary>
	/// Verifies that with date parsing off an array of date-shaped strings reaches the provider as a list of strings.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteScalarV2Async_WithDateParsingOffAndAnArray_HandsTheProviderAListOfStrings()
	{
		// Arrange
		using DatabaseTestHost host = new(options => options.ParseDateParameters = false);
		JArray dates = [OFFSET_DATE];

		// Act
		await host.Activities.ExecuteScalarV2Async("SELECT count(*) FROM t WHERE d = ANY(@days)", new() { ["days"] = dates });

		// Assert
		Assert.Equal([OFFSET_DATE], Assert.IsType<List<string>>(host.Command.Parameter("days").Value));
	}

	/// <summary>
	/// Verifies that the parameter hook of the options sees the converted value, so a consumer can still adjust the provider parameter.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteNonQueryV2Async_ConfigureDbParameter_SeesTheConvertedValue()
	{
		// Arrange
		List<object?> seen = [];
		using DatabaseTestHost host = new(options => options.ConfigureDbParameter = (DbParameter parameter) => seen.Add(parameter.Value));

		// Act
		await host.Activities.ExecuteNonQueryV2Async("UPDATE t SET a = 1 WHERE d >= @since", new() { ["since"] = OFFSET_DATE });

		// Assert
		Assert.Equal(_offsetDateAsUtc, Assert.IsType<DateTime>(Assert.Single(seen)));
	}
}
