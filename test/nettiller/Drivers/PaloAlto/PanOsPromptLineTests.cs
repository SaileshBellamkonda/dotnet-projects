// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.NetTiller.Core.Drivers;

namespace GoldBull.NetTiller.Drivers.PaloAlto.Tests;

/// <summary>Tests which lines of a reply the PAN-OS description takes for the prompt's own, and which for those of a firewall that is still starting.</summary>
public sealed class PanOsPromptLineTests
{
	[Theory]
	[InlineData("[edit]", true)]
	[InlineData("[edit] ", true)]
	[InlineData("[edit deviceconfig system]", true)]
	[InlineData("[EDIT]", false)]
	[InlineData("[Edit]", false)]
	[InlineData("set [edit]", false)]
	[InlineData("[edit] is a line of data", false)]
	[InlineData("{master:0}", false)]
	[InlineData("}", false)]
	public void ContextLinePatternLineIsTakenOnlyAsThePlaceLine(string line, bool taken)
	{
		string pattern = PanOsPlatform.Descriptor.Prompt.ContextLinePattern!;
		RegexOptions options = PanOsPlatform.Descriptor.Prompt.ContextLinePatternOptions;

		Assert.Equal(taken, Regex.IsMatch(line, pattern, options, TimeSpan.FromSeconds(1)));
	}

	[Fact]
	public void DescriptorPromptLinesInsideAnOutputAreData()
	{
		Assert.False(PanOsPlatform.Descriptor.Prompt.StripsEveryPromptLine);
		Assert.Empty(PanOsPlatform.Descriptor.Validate());
	}

	[Theory]
	[InlineData("Cannot connect to management server", true)]
	[InlineData("login banner\nForced session timeout from management server", true)]
	[InlineData("  Cannot connect to management server.", true)]
	[InlineData("Server timeout : Session timed out", false)]
	[InlineData("see: Cannot connect to management server", false)]
	public void StartingUpPatternTextIsTakenOnlyAtTheStartOfALine(string text, bool starting)
	{
		PromptSpec prompt = PanOsPlatform.Descriptor.Prompt;

		Assert.Equal(starting, Regex.IsMatch(text, prompt.StartingUpPattern!, prompt.StartingUpPatternOptions, TimeSpan.FromSeconds(1)));
	}
}
