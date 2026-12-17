// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

public sealed partial class ExtractTraceTests
{
	/// <summary>A set holds the entries of its templates in template order, each with the name of its template as source.</summary>
	[Fact]
	public void Extract_Trace_Set_HoldsTheTemplatesInOrderWithTheirNames()
	{
		// Arrange
		TemplateSet set = CreateSet(["first", "second"], HOSTS, ADDRESSES);
		string[] expected =
		[
			"1 Start first [7(ID=1,NAME=a) record=emit flow= next=Start]",
			"2 Start first []",
			"1 Start second []",
			"2 Start second [7(ID=1,IP=x) record=emit flow= next=Start]",
		];

		// Act
		ExtractResult result = set.Extract("host 1 a\nip 1 x\n", Traced());

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(expected, Show(result));
		Assert.False(result.Trace!.IsTruncated);
	}

	/// <summary>The templates of a set share one limit.</summary>
	/// <param name="maxLines">The limit.</param>
	/// <param name="fromTheFirst">The entries of the first template.</param>
	/// <param name="fromTheSecond">The entries of the second template.</param>
	/// <param name="truncated">Whether the trace is truncated.</param>
	[Theory]
	[InlineData(1, 1, 0, true)]
	[InlineData(2, 2, 0, true)]
	[InlineData(3, 2, 1, true)]
	[InlineData(4, 2, 2, false)]
	[InlineData(5, 2, 2, false)]
	public void Extract_Trace_Set_SharesOneLimit(int maxLines, int fromTheFirst, int fromTheSecond, bool truncated)
	{
		// Arrange
		TemplateSet set = CreateSet(["first", "second"], HOSTS, ADDRESSES);

		// Act
		ExtractResult result = set.Extract("host 1 a\nip 1 x\n", Traced(maxLines));

		// Assert
		Assert.NotNull(result.Trace);
		Assert.Equal(fromTheFirst, result.Trace.Lines.Count(static line => line.Source == "first"));
		Assert.Equal(fromTheSecond, result.Trace.Lines.Count(static line => line.Source == "second"));
		Assert.Equal(fromTheFirst + fromTheSecond, result.Trace.Lines.Count);
		Assert.Equal(truncated, result.Trace.IsTruncated);
	}

	/// <summary>An unnamed set has entries without a source, and a set of one named template stamps its name.</summary>
	[Fact]
	public void Extract_Trace_Set_SourceIsTheTemplateNameOrNull()
	{
		// Arrange
		TemplateSet unnamed = CreateSet(null, HOSTS, ADDRESSES);
		TemplateSet single = CreateSet(["only"], HOSTS);

		string?[] noSources = [null, null];

		// Act
		ExtractResult fromUnnamed = unnamed.Extract("host 1 a\n", Traced());
		ExtractResult fromSingle = single.Extract("host 1 a\n", Traced());

		// Assert
		Assert.Equal(noSources, fromUnnamed.Trace!.Lines.Select(static line => line.Source).ToArray());
		Assert.Equal(["only"], fromSingle.Trace!.Lines.Select(static line => line.Source).ToArray());
	}

	/// <summary>A set gives the same trace through every input form, whether it streams the reader (one template) or reads it first.</summary>
	/// <param name="templateCount">The number of templates of the set.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void Extract_Trace_Set_IsTheSameThroughEveryInputForm(int templateCount)
	{
		// Arrange
		TemplateSet set = templateCount == 1 ? CreateSet(["first"], HOSTS) : CreateSet(["first", "second"], HOSTS, ADDRESSES);
		const string TEXT = "host 1 a\nip 1 x\n";
		string[] expected = Show(set.Extract(TEXT, Traced()));
		Assert.Equal(2 * templateCount, expected.Length);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			Assert.Equal(expected, Show(RunForm(set, TEXT, form, Traced())));
		}
	}

	/// <summary>A set whose template fails keeps the entries of the templates up to the failure; the later lines of the failed template and the later templates have none.</summary>
	[Fact]
	public void Extract_Trace_Set_FailedTemplate_KeepsTheEntriesUpToTheFailure()
	{
		// Arrange
		TemplateSet set = CreateSet(["first", "second", "third"], KEYED_ID_NAME, KEYED_ID_IP_ABORTING, KEYED_ID_NAME);

		// Act
		ExtractResult result = set.Extract("1 a\nx\n2 b\n", Traced());

		// Assert
		Assert.False(result.Succeeded);
		Assert.NotNull(result.Trace);
		Assert.Equal(
			["first:1", "first:2", "first:3", "second:1", "second:2"],
			result.Trace.Lines.Select(static line => line.Source + ":" + Inv(line.LineNumber)).ToArray());
		Assert.Equal("abort", Assert.Single(result.Trace.Lines[^1].Rules).FlowAction);
	}

	/// <summary>A set whose reader or span is over the input limit before a template runs has an empty trace.</summary>
	/// <param name="form">The input form, by name.</param>
	[Theory]
	[InlineData(nameof(InputForm.Span))]
	[InlineData(nameof(InputForm.Reader))]
	[InlineData(nameof(InputForm.AsyncReader))]
	public void Extract_Trace_Set_InputOverTheLimit_HasAnEmptyTrace(string form)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(form);
		TemplateSet set = CreateSet(["first", "second"], HOSTS, ADDRESSES);

		// Act
		ExtractResult result = RunForm(
			set,
			"host 1 a\n",
			Enum.Parse<InputForm>(form),
			Traced(limits: ExtractLimits.Default with { MaxInputChars = 3 }));

		// Assert
		Assert.False(result.Succeeded);
		Assert.NotNull(result.Trace);
		Assert.Empty(result.Trace.Lines);
		Assert.False(result.Trace.IsTruncated);
	}
}
