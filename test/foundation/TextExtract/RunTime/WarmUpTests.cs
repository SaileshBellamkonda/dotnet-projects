// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Text.RegularExpressions;

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Shared;

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of <see cref="TextExtractTemplate.Prepare(CancellationToken)"/> and <see cref="TemplateSet.Prepare(CancellationToken)"/>:
/// they build every screen at once, stop between screens when cancelled and change no result.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work over a few lines.")]
public sealed class WarmUpTests
{
	private const string INPUT = "name a\nid b;\nother\nname c\n";

	private static readonly TimeSpan WAIT = TimeSpan.FromSeconds(30);

	// Every rule but the second can have a screen; that one has a look-ahead, which the non-backtracking engine does not support.
	private static readonly string SOURCE = Lines("textextract 1", "field NAME `\\S+?`", "state Start", "  match `name {{NAME}}$` then emit", "  match `id {{NAME}}(?=;)` then emit", "  match `go$` then goto Next", "state Next", "  match `x {{NAME}}$` then emit");

	/// <summary>No screen is built by reading; after the call every rule that can have one has it, and no other rule has.</summary>
	[Fact]
	public void Prepare_Template_BuildsEveryScreenThatCanBeBuilt()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(SOURCE);
		bool[] before = ScreensBuilt(template);

		// Act
		template.Prepare();

		// Assert
		Assert.Equal([false, false, false, false], before);
		Assert.Equal([true, false, true, true], ScreensBuilt(template));
	}

	/// <summary>Every template of a set is prepared.</summary>
	[Fact]
	public void Prepare_Set_BuildsTheScreensOfEveryTemplate()
	{
		// Arrange
		TextExtractTemplate first = TextExtractTemplate.ParseOrThrow(TemplateTexts.KEYED_ID_NAME);
		TextExtractTemplate second = TextExtractTemplate.ParseOrThrow(TemplateTexts.KEYED_ID_IP);
		TemplateSet set = TemplateSet.Create("pair", [first, second], ["first", "second"]).Set!;

		// Act
		set.Prepare();

		// Assert
		Assert.Equal([true], ScreensBuilt(first));
		Assert.Equal([true], ScreensBuilt(second));
	}

	/// <summary>A cancelled token stops the call before any screen is built.</summary>
	[Fact]
	public void Prepare_Cancelled_BuildsNothing()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(SOURCE);
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act
		Action act = () => template.Prepare(cancellation.Token);

		// Assert
		Assert.Throws<OperationCanceledException>(act);
		Assert.Equal([false, false, false, false], ScreensBuilt(template));
	}

	/// <summary>A cancellation while a screen is built stops the call before the next one.</summary>
	[Fact]
	public void Prepare_CancelledWhileBuilding_StopsBeforeTheNextScreen()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(SOURCE);
		using CancellationTokenSource cancellation = new();
		CancelWhenBuilt(template.States[0].Rules[0], cancellation);

		// Act
		Action act = () => template.Prepare(cancellation.Token);

		// Assert
		Assert.Throws<OperationCanceledException>(act);
		Assert.Equal([true, false, false, false], ScreensBuilt(template));
	}

	/// <summary>A set observes the token of the call in each of its templates.</summary>
	[Fact]
	public void Prepare_SetCancelledWhileBuilding_LeavesTheLaterTemplates()
	{
		// Arrange
		TextExtractTemplate first = TextExtractTemplate.ParseOrThrow(TemplateTexts.KEYED_ID_NAME);
		TextExtractTemplate second = TextExtractTemplate.ParseOrThrow(TemplateTexts.KEYED_ID_IP);
		TemplateSet set = TemplateSet.Create("pair", [first, second], ["first", "second"]).Set!;
		using CancellationTokenSource cancellation = new();
		CancelWhenBuilt(first.States[0].Rules[0], cancellation);

		// Act
		Action act = () => set.Prepare(cancellation.Token);

		// Assert
		Assert.Throws<OperationCanceledException>(act);
		Assert.Equal([false], ScreensBuilt(second));
	}

	/// <summary>A prepared template gives the records and statistics of one that was not prepared.</summary>
	[Fact]
	public void Prepare_ThenExtract_GivesTheResultOfAnUnpreparedTemplate()
	{
		// Arrange
		TextExtractTemplate unprepared = TextExtractTemplate.ParseOrThrow(SOURCE);
		TextExtractTemplate prepared = TextExtractTemplate.ParseOrThrow(SOURCE);

		// Act
		prepared.Prepare();
		ExtractResult expected = unprepared.Extract(INPUT);
		ExtractResult actual = prepared.Extract(INPUT);

		// Assert
		Assert.Equal(["a", "b", "c"], actual.Records.Select(static record => record["NAME"].Text));
		Assert.Equal(expected.Records.Select(static record => record["NAME"].Text), actual.Records.Select(static record => record["NAME"].Text));
		Assert.Equal(expected.Statistics, actual.Statistics);
	}

	/// <summary>
	/// A call while an extraction is held in the middle of its input builds the screens that the extraction has not built, and the
	/// extraction goes on to its end with them. The reader holds the extraction, so the order of the two does not depend on timing.
	/// </summary>
	[Fact]
	public async Task Prepare_WhileAnExtractionIsHeld_BuildsTheRestAndTheExtractionFinishes()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(SOURCE);
		using ManualResetEventSlim held = new(false);
		using ManualResetEventSlim release = new(false);
		using HoldingReader reader = new(INPUT, "name a\n".Length, held, release);

		// Act
		Task<ExtractResult> extraction = Task.Run(() => template.Extract(reader), TestContext.Current.CancellationToken);
		Assert.True(held.Wait(WAIT, TestContext.Current.CancellationToken), "The extraction did not ask for more input.");
		bool[] during = ScreensBuilt(template);
		template.Prepare();
		bool[] prepared = ScreensBuilt(template);
		release.Set();
		ExtractResult result = await extraction.WaitAsync(WAIT, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([true, false, false, false], during);
		Assert.Equal([true, false, true, true], prepared);
		Assert.Equal(["a", "b", "c"], result.Records.Select(static record => record["NAME"].Text));
	}

	/// <summary>
	/// Several threads may prepare and extract at the same time. Whether two of them meet inside the build of one screen is left to
	/// chance: nothing outside the lazy that publishes a screen can hold its build open.
	/// </summary>
	[Fact]
	public void Prepare_FromSeveralThreadsWhileExtracting_LeavesOnePreparedTemplate()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(SOURCE);
		string[][] names = new string[16][];

		// Act
		_ = Parallel.For(0, names.Length, index =>
		{
			template.Prepare();
			names[index] = [.. template.Extract(INPUT).Records.Select(static record => record["NAME"].Text)];
		});

		// Assert
		Assert.All(names, static found => Assert.Equal(["a", "b", "c"], found));
		Assert.Equal([true, false, true, true], ScreensBuilt(template));
	}

	// Replaces the screen of a rule with one whose building cancels the source.
	private static void CancelWhenBuilt(CompiledRule rule, CancellationTokenSource cancellation)
	{
		FieldInfo? screen = typeof(CompiledRule).GetField("_screen", BindingFlags.NonPublic | BindingFlags.Instance);
		Assert.NotNull(screen);
		screen.SetValue(rule, new Lazy<Regex?>(() =>
		{
			cancellation.Cancel();
			return null;
		}));
	}

	private static bool[] ScreensBuilt(TextExtractTemplate template)
	{
		FieldInfo? screen = typeof(CompiledRule).GetField("_screen", BindingFlags.NonPublic | BindingFlags.Instance);
		Assert.NotNull(screen);
		return [.. template.States.SelectMany(static state => state.Rules).Select(rule => ((Lazy<Regex?>)screen.GetValue(rule)!).IsValueCreated)];
	}

	// Gives the text up to a position, then holds the call that asks for more until it is released.
	private sealed class HoldingReader(string text, int holdAt, ManualResetEventSlim held, ManualResetEventSlim release) : TextReader
	{
		private int _position;

		public override int Read(char[] buffer, int index, int count)
		{
			if (_position == holdAt)
			{
				held.Set();
				Assert.True(release.Wait(WAIT), "The extraction was not released.");
			}

			int length = Math.Min(count, (_position < holdAt ? holdAt : text.Length) - _position);
			text.CopyTo(_position, buffer, index, length);
			_position += length;
			return length;
		}
	}
}
