// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The work of a check grows with the lines of a configuration, not with the ways its blocks nest.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CheckRunnerTests
{
	// Every line of a chain of blocks is the parent of the next one, so each level of the rule finds the same blocks again and again.
	[Fact]
	public void Run_NestedSectionsOverNestedBlocks_AsksEachPatternOnceALine()
	{
		StringBuilder text = new();
		for (int depth = 0; depth < 20; depth++)
		{
			_ = text.Append(' ', depth).Append("block\n");
		}

		string check = """{ "kind": "present", "literal": "block" }""";
		for (int level = 0; level < 3; level++)
		{
			check = $$"""{ "kind": "section", "literal": "block", "checks": [ {{check}} ] }""";
		}

		(CheckRunner runner, CheckResult result, int lines) = Run(check, text.ToString());

		Assert.Equal(ComplianceOutcome.Failed, result.Outcome);
		Assert.InRange(runner.Matches, 1, 4 * lines);
	}

	// The lines before a step are looked at again for the order, which must not match a pattern against them twice.
	[Fact]
	public void Run_AnOrderedCheckOfManySteps_AsksEachPatternOnceALine()
	{
		StringBuilder text = new();
		for (int line = 0; line < 50; line++)
		{
			_ = text.Append("hostname edge-1\n");
		}

		_ = text.Append("one\ntwo\nthree\nfour\n");
		const string CHECK = """{ "kind": "ordered", "lines": [ { "literal": "one" }, { "literal": "two" }, { "literal": "three" }, { "literal": "four" } ] }""";

		(CheckRunner runner, CheckResult result, int lines) = Run(CHECK, text.ToString());

		Assert.Equal(ComplianceOutcome.Passed, result.Outcome);
		Assert.InRange(runner.Matches, 1, 4 * lines);
	}

	private static (CheckRunner Runner, CheckResult Result, int Lines) Run(string check, string text)
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", check)));
		EvaluatedConfiguration configuration = EvaluatedConfiguration.Read(text, "cisco_ios")!;
		CheckRunner runner = new(configuration);
		return (runner, runner.Run(pack.Rules[0].Check, 0, configuration.Lines.Count), configuration.Lines.Count);
	}
}
