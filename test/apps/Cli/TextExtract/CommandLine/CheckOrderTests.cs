// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of the order of the checks that decide which usage error is reported (section 4 of docs/dev/textextract/converter-spec.md): (1) the command line, (2) the source
/// directory exists, (3) the tag, (4) the prefix, (5) the platform file given with <c>--platforms</c> can be read and is valid, (6) <c>index</c> then
/// <c>LICENSE</c> exist, (7) every file is valid UTF-8 in processing order, (8) the output directory can be created.
/// </summary>
/// <remarks>
/// The wording of the messages is not specified, so the order is observed by comparison: for a defect X that is checked before a
/// defect Y, the line on standard error for both defects together must be the line for X alone, in the same directories with the
/// same arguments. The comparison only tells something when the two defects give different lines, which the tests check first; if
/// they do not, the order cannot be observed on standard error and the test says so.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CheckOrderTests
{
	private enum Defect
	{
		CommandLine,
		SourceMissing,
		Tag,
		Prefix,
		PlatformFile,
		IndexMissing,
		LicenseMissing,
		InvalidUtf8,
		OutputUncreatable,
	}

	/// <summary>Gets every pair of defects whose checks are in the order of the specification and that can occur together.</summary>
	public static TheoryData<string, string> DefectPairs
	{
		get
		{
			TheoryData<string, string> pairs = new();
			Defect[] all = Enum.GetValues<Defect>();
			for (int i = 0; i < all.Length; i++)
			{
				for (int j = i + 1; j < all.Length; j++)
				{
					// A missing source directory contains no index, no licence and no file to be invalid.
					bool impliedBySourceMissing = all[i] == Defect.SourceMissing && all[j] is Defect.IndexMissing or Defect.LicenseMissing or Defect.InvalidUtf8;
					if (!impliedBySourceMissing)
					{
						pairs.Add(all[i].ToString(), all[j].ToString());
					}
				}
			}

			return pairs;
		}
	}

	/// <summary>The defect that is checked earlier decides the line on standard error, whatever the later defect is.</summary>
	/// <param name="earlier">The defect checked first.</param>
	/// <param name="later">The defect checked later.</param>
	[Theory]
	[MemberData(nameof(DefectPairs))]
	public void Run_TwoDefects_ReportsTheOneCheckedFirst(string earlier, string later)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		Defect first = Enum.Parse<Defect>(earlier);
		Defect second = Enum.Parse<Defect>(later);

		// Act
		ProbeResult onlyFirst = workspace.RunWith(Configure(workspace, first));
		ProbeResult onlySecond = workspace.RunWith(Configure(workspace, second));
		ProbeResult both = workspace.RunWith(Configure(workspace, first, second));

		// Assert
		BundleAssert.UsageError(onlyFirst);
		BundleAssert.UsageError(onlySecond);
		BundleAssert.UsageError(both);
		Assert.NotEqual(onlyFirst.StandardError, onlySecond.StandardError);
		Assert.Equal(onlyFirst.StandardError, both.StandardError);
	}

	/// <summary>
	/// Several templates that are not valid UTF-8: the first in processing order (ordinal order of the names, upper case before lower
	/// case) is the one reported.
	/// </summary>
	[Fact]
	public void Run_TwoTemplatesThatAreNotValidUtf8_ReportsTheFirstInOrdinalOrder()
	{
		// Arrange
		using BundleWorkspace workspace = new();

		// Act
		ProbeResult onlyLower = workspace.RunWith(ConfigureInvalidFiles(workspace, lower: true, upper: false, index: false));
		ProbeResult onlyUpper = workspace.RunWith(ConfigureInvalidFiles(workspace, lower: false, upper: true, index: false));
		ProbeResult both = workspace.RunWith(ConfigureInvalidFiles(workspace, lower: true, upper: true, index: false));

		// Assert
		BundleAssert.UsageError(onlyLower);
		BundleAssert.UsageError(onlyUpper);
		BundleAssert.UsageError(both);
		Assert.NotEqual(onlyLower.StandardError, onlyUpper.StandardError);
		Assert.Equal(onlyUpper.StandardError, both.StandardError);
	}

	/// <summary>The index is processed last: an invalid template is reported before an invalid index.</summary>
	[Fact]
	public void Run_InvalidTemplateAndInvalidIndex_ReportsTheTemplate()
	{
		// Arrange
		using BundleWorkspace workspace = new();

		// Act
		ProbeResult onlyTemplate = workspace.RunWith(ConfigureInvalidFiles(workspace, lower: true, upper: false, index: false));
		ProbeResult onlyIndex = workspace.RunWith(ConfigureInvalidFiles(workspace, lower: false, upper: false, index: true));
		ProbeResult both = workspace.RunWith(ConfigureInvalidFiles(workspace, lower: true, upper: false, index: true));

		// Assert
		BundleAssert.UsageError(onlyTemplate);
		BundleAssert.UsageError(onlyIndex);
		BundleAssert.UsageError(both);
		Assert.NotEqual(onlyTemplate.StandardError, onlyIndex.StandardError);
		Assert.Equal(onlyTemplate.StandardError, both.StandardError);
	}

	private static string[] Configure(BundleWorkspace workspace, params ReadOnlySpan<Defect> defects)
	{
		workspace.Reset();
		workspace.AddMinimalCollection();
		List<string> arguments = ["convert", workspace.Source, workspace.Output];
		foreach (Defect defect in defects)
		{
			switch (defect)
			{
				case Defect.CommandLine:
					arguments.Add("--bogus");
					break;
				case Defect.SourceMissing:
					arguments[1] = Path.Combine(workspace.Root, "no-such-directory");
					break;
				case Defect.Tag:
					arguments.AddRange(["--tag", " v1"]);
					break;
				case Defect.Prefix:
					arguments.AddRange(["--source-prefix", "no-trailing-slash"]);
					break;
				case Defect.PlatformFile:
					arguments.AddRange(["--platforms", Path.Combine(workspace.Root, "no-such-platforms.txt")]);
					break;
				case Defect.IndexMissing:
					workspace.RemoveSource("index");
					break;
				case Defect.LicenseMissing:
					workspace.RemoveSource("LICENSE");
					break;
				case Defect.InvalidUtf8:
					workspace.AddSourceBytes("a.textfsm", [0x23, 0x20, 0xFF, 0x0A]);
					break;
				case Defect.OutputUncreatable:
					File.WriteAllText(workspace.Output, "I am a file");
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(defects), defect, "Unknown defect.");
			}
		}

		return [.. arguments];
	}

	private static string[] ConfigureInvalidFiles(BundleWorkspace workspace, bool lower, bool upper, bool index)
	{
		workspace.Reset();
		workspace.AddMinimalCollection();
		workspace.AddSource("B.textfsm", SampleTexts.GoodLegacy("B", "b"));
		if (lower)
		{
			workspace.AddSourceBytes("a.textfsm", [0x23, 0x20, 0xFF, 0x0A]);
		}

		if (upper)
		{
			workspace.AddSourceBytes("B.textfsm", [0x23, 0x20, 0xFF, 0x0A]);
		}

		if (index)
		{
			workspace.AddSourceBytes("index", [0x23, 0x20, 0xFF, 0x0A]);
		}

		return ["convert", workspace.Source, workspace.Output];
	}
}
