// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// Covers <see cref="WorkflowLiveChoice"/>: the choices there are, their names, and reading one back from the browser.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowLiveChoiceTests
{
	[Fact]
	public void TheIntervals_AreOneTwoFiveTenAndThirtySeconds()
		=> Assert.Equal(
			[TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)],
			WorkflowLiveChoice.Intervals);

	[Theory]
	[InlineData(1, "1s", "1 s")]
	[InlineData(2, "2s", "2 s")]
	[InlineData(5, "5s", "5 s")]
	[InlineData(10, "10s", "10 s")]
	[InlineData(30, "30s", "30 s")]
	public void AnInterval_IsNamedByItsSeconds(int seconds, string key, string label)
	{
		WorkflowLiveChoice choice = WorkflowLiveChoice.Every(TimeSpan.FromSeconds(seconds));

		Assert.Equal(key, choice.Key);
		Assert.Equal(label, choice.Label);
		Assert.Equal(TimeSpan.FromSeconds(seconds), choice.Interval);
		Assert.False(choice.IsLive);
		Assert.False(choice.IsOff);
	}

	[Fact]
	public void LiveAndOff_HaveNoInterval()
	{
		Assert.Equal("live", WorkflowLiveChoice.Live.Key);
		Assert.Equal("Live", WorkflowLiveChoice.Live.Label);
		Assert.True(WorkflowLiveChoice.Live.IsLive);
		Assert.Null(WorkflowLiveChoice.Live.Interval);
		Assert.Equal("off", WorkflowLiveChoice.Off.Key);
		Assert.True(WorkflowLiveChoice.Off.IsOff);
		Assert.Null(WorkflowLiveChoice.Off.Interval);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(3)]
	[InlineData(60)]
	public void AnIntervalThatIsNotOffered_IsRefused(int seconds)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => WorkflowLiveChoice.Every(TimeSpan.FromSeconds(seconds)));

	[Theory]
	[InlineData("live")]
	[InlineData("off")]
	[InlineData("1s")]
	[InlineData("2s")]
	[InlineData("5s")]
	[InlineData("10s")]
	[InlineData("30s")]
	public void AKey_IsReadBackAsTheSameChoice(string key)
	{
		Assert.True(WorkflowLiveChoice.TryParse(key, out WorkflowLiveChoice? choice));
		Assert.Equal(key, choice.Key);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("s")]
	[InlineData("LIVE")]
	[InlineData("0s")]
	[InlineData("3s")]
	[InlineData("-5s")]
	[InlineData("5")]
	[InlineData("5 s")]
	[InlineData("99999999999s")]
	public void TextThatIsNoChoice_IsNotRead(string? text)
	{
		Assert.False(WorkflowLiveChoice.TryParse(text, out WorkflowLiveChoice? choice));
		Assert.Null(choice);
	}
}
