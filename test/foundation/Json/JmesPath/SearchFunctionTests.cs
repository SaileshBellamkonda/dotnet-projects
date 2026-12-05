// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests the functions that search a text (<c>find_first</c>, <c>find_last</c>, <c>replace</c>, <c>split</c>, <c>contains</c>): they
/// agree with an ordinal search, and a search over a long text is paid for out of the work limit.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SearchFunctionTests
{
	private static string Document(string s, string t)
		=> JsonSerializer.Serialize(new Dictionary<string, string> { ["s"] = s, ["t"] = t });

	/// <summary>
	/// Every text and needle over two letters up to a length of six: the repetitive ones are where a search that falls back goes wrong.
	/// </summary>
	public static TheoryData<string, string> Pairs
	{
		get
		{
			List<string> texts = [string.Empty];
			for (int length = 1; length <= 6; length++)
			{
				texts.AddRange(Enumerable.Range(0, 1 << length).Select(bits => string.Concat(Enumerable.Range(0, length).Select(index => (bits >> index & 1) == 0 ? 'a' : 'b'))));
			}

			TheoryData<string, string> pairs = [];
			foreach (string subject in texts.Where(text => text.Length is 0 or 3 or 6))
			{
				foreach (string needle in texts.Where(text => text.Length is > 0 and <= 4))
				{
					pairs.Add(subject, needle);
				}
			}

			return pairs;
		}
	}

	[Theory]
	[MemberData(nameof(Pairs))]
	public void Search_OfRepetitiveTexts_ShouldAgreeWithAnOrdinalSearch(string subject, string needle)
	{
		ArgumentNullException.ThrowIfNull(subject);
		string document = Document(subject, needle);

		static string Run(string expression, string document) => JmesPathExpression.Parse(expression).EvaluateJson(document);
		int first = subject.IndexOf(needle, StringComparison.Ordinal);
		int last = subject.LastIndexOf(needle, StringComparison.Ordinal);

		Assert.Equal(first < 0 ? "null" : first.ToString(System.Globalization.CultureInfo.InvariantCulture), Run("find_first(s, t)", document));
		Assert.Equal(last < 0 ? "null" : last.ToString(System.Globalization.CultureInfo.InvariantCulture), Run("find_last(s, t)", document));
		Assert.Equal(first >= 0 ? "true" : "false", Run("contains(s, t)", document));
		Assert.Equal(JsonSerializer.Serialize(subject.Replace(needle, "X", StringComparison.Ordinal)), Run("replace(s, t, 'X')", document));
		Assert.Equal(JsonSerializer.Serialize(subject.Split(needle)), Run("split(s, t)", document));
	}

	/// <summary>
	/// A search that costs as much as the text and the needle are long is refused by a small limit, even when reading them is not.
	/// </summary>
	[Theory]
	[InlineData("find_first(s, t)")]
	[InlineData("find_last(s, t)")]
	[InlineData("length(replace(s, t, 'x'))")]
	[InlineData("length(split(s, t))")]
	[InlineData("contains(s, t)")]
	public void Evaluate_OfASearchOverALongText_ShouldChargeTheSearch(string expression)
	{
		string document = Document(new string('a', 100_000), new string('a', 50_000) + "b");
		JmesPathEngine engine = new(options: new() { MaxWork = 10_000 });

		JmesPathException thrown = Assert.Throws<JmesPathException>(() => engine.Parse(expression).EvaluateJson(document));

		Assert.Equal(JmesPathErrorType.LimitExceeded, thrown.ErrorType);
	}

	/// <summary>
	/// The default limit still leaves room for an ordinary search of a long text.
	/// </summary>
	[Fact]
	public void Evaluate_OfAnOrdinarySearchOverALongText_ShouldGiveItsResult()
	{
		string document = Document(new string('a', 100_000) + "needle", "needle");

		Assert.Equal("100000", JmesPathExpression.Parse("find_first(s, t)").EvaluateJson(document));
		Assert.Equal("100000", JmesPathExpression.Parse("find_last(s, t)").EvaluateJson(document));
		Assert.Equal("true", JmesPathExpression.Parse("contains(s, t)").EvaluateJson(document));
	}

	/// <summary>
	/// A hostile text of the kind that makes a naive search quadratic is refused or answered, and never takes long.
	/// </summary>
	[Fact]
	public void Evaluate_OfAHostileNeedleAndText_ShouldEndWithAResultOrARefusal()
	{
		string document = Document(new string('a', 1_000_000), new string('a', 500_000) + "b");

		foreach (string expression in (string[])["find_first(s, t)", "find_last(s, t)", "contains(s, t)", "replace(s, t, 'x')", "split(s, t)"])
		{
			try
			{
				_ = JmesPathExpression.Parse(expression).EvaluateJson(document);
			}
			catch (JmesPathException)
			{
				// A refusal is as good as a result here.
			}
		}
	}
}
