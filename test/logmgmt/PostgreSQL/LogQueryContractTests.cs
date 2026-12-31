// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Buffers.Text;

namespace GoldBull.LogMgmt;

/// <summary>The checks of a log query and of its cursor. The limits are those of the public constants of <see cref="LogQuery"/>.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogQueryContractTests
{
	private static readonly DateTimeOffset s_from = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);

	private static LogQuery Query => new() { From = s_from, To = s_from.AddDays(1) };

	[Fact]
	public void Validate_CompleteQuery_Passes()
	{
		Query.Validate();

		Assert.Equal(100, Query.PageSize);
		Assert.False(Query.SearchExceptionText);
	}

	[Fact]
	public void Validate_MissingRange_Throws()
	{
		Assert.Throws<ArgumentException>(static () => new LogQuery().Validate());
		Assert.Throws<ArgumentException>(static () => (Query with { From = null }).Validate());
		Assert.Throws<ArgumentException>(static () => (Query with { To = null }).Validate());
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Validate_ToNotAfterFrom_Throws(int days)
		=> Assert.Throws<ArgumentException>(() => (Query with { To = s_from.AddDays(days) }).Validate());

	[Fact]
	public void Validate_RangeOverTheLimit_Throws()
	{
		(Query with { To = s_from.AddDays(31) }).Validate();

		Assert.Throws<ArgumentException>(static () => (Query with { To = s_from.AddDays(31).AddTicks(1) }).Validate());
		Assert.Throws<ArgumentException>(static () => (Query with { To = s_from.AddHours(2) }).Validate(TimeSpan.FromHours(1)));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(501)]
	public void Validate_PageSizeOutOfBounds_Throws(int pageSize)
		=> Assert.Throws<ArgumentException>(() => (Query with { PageSize = pageSize }).Validate());

	[Fact]
	public void Validate_MoreThanEightProperties_Throws()
	{
		static LogQuery With(int count) => Query with
		{
			Properties = Enumerable.Range(0, count).ToDictionary(static i => $"key{i}", static _ => "value"),
		};

		With(8).Validate();

		Assert.Throws<ArgumentException>(static () => With(9).Validate());
	}

	[Fact]
	public void Validate_UnknownLevel_Throws()
	{
		(Query with { MinimumLevel = "Error" }).Validate();

		Assert.Throws<ArgumentException>(static () => (Query with { MinimumLevel = "error" }).Validate());
	}

	// PostgreSQL text cannot hold U+0000, so a query with it can only fail in the database.
	[Fact]
	public void Validate_NulCharacter_Throws()
	{
		Assert.Throws<ArgumentException>(static () => (Query with { Text = "a\0b" }).Validate());
		Assert.Throws<ArgumentException>(static () => (Query with { TraceId = "\0" }).Validate());
		Assert.Throws<ArgumentException>(static () => (Query with { SpanId = "\0" }).Validate());
		Assert.Throws<ArgumentException>(static () => (Query with { Properties = new Dictionary<string, string> { ["k"] = "\0" } }).Validate());
		Assert.Throws<ArgumentException>(static () => (Query with { Properties = new Dictionary<string, string> { ["\0"] = "v" } }).Validate());
	}

	[Fact]
	public void Cursor_SameFilter_HoldsThePosition()
	{
		Guid id = Guid.NewGuid();
		DateTimeOffset timestamp = s_from.AddHours(1).AddTicks(10);
		Guid first = Guid.NewGuid();
		Guid second = Guid.NewGuid();
		LogQuery query = Query with
		{
			ApplicationIds = [first, second],
			Properties = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" },
		};
		string cursor = LogQueryCursor.Encode(query, timestamp, id);

		// Neither the page size, the order of the filter values nor the offset of a time changes the filter.
		LogQuery same = query with
		{
			From = s_from.ToOffset(TimeSpan.FromHours(2)),
			ApplicationIds = [second, first],
			Properties = new Dictionary<string, string> { ["b"] = "2", ["a"] = "1" },
			PageSize = 7,
			Cursor = cursor,
		};
		same.Validate();

		Assert.Equal(new LogQueryCursor(timestamp, id), LogQueryCursor.Decode(same, cursor));
	}

	[Fact]
	public void Cursor_OtherFilter_Throws()
	{
		string cursor = LogQueryCursor.Encode(Query, s_from, Guid.NewGuid());
		LogQuery[] others =
		[
			Query with { From = s_from.AddTicks(10) },
			Query with { To = s_from.AddDays(2) },
			Query with { ApplicationIds = [] },
			Query with { MinimumLevel = "Error" },
			Query with { TraceId = "t" },
			Query with { SpanId = "t" },
			Query with { Text = "t" },
			Query with { SearchExceptionText = true },
			Query with { HasException = false },
			Query with { Properties = new Dictionary<string, string> { ["a"] = "1" } },
		];

		Assert.All(others, other => Assert.Throws<ArgumentException>(() => (other with { Cursor = cursor }).Validate()));
	}

	[Theory]
	[InlineData("")]
	[InlineData("not a cursor")]
	[InlineData("AAAA")]
	public void Cursor_Unreadable_Throws(string cursor)
		=> Assert.Throws<ArgumentException>(() => (Query with { Cursor = cursor }).Validate());

	// The time of a cursor is read from the caller's text, so one that is no time at all has to be refused.
	[Theory]
	[InlineData(-1L)]
	[InlineData(long.MaxValue)]
	public void Cursor_ImpossibleTime_Throws(long ticks)
	{
		byte[] bytes = Base64Url.DecodeFromChars(LogQueryCursor.Encode(Query, s_from, Guid.NewGuid()));
		BinaryPrimitives.WriteInt64BigEndian(bytes.AsSpan(1), ticks);

		Assert.Throws<ArgumentException>(() => (Query with { Cursor = Base64Url.EncodeToString(bytes) }).Validate());
	}
}
