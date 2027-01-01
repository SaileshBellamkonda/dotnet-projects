// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Invented test reports in the TRX format.
/// </summary>
internal static class SampleTrx
{
	public static string Create(params string[] results)
		=> $"""
		<?xml version="1.0" encoding="utf-8"?>
		<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
		<Results>{string.Concat(results)}</Results>
		</TestRun>
		""";

	public static string Passed(string name) => $"""<UnitTestResult testName="{name}" outcome="Passed" />""";

	public static string Skipped(string name) => $"""<UnitTestResult testName="{name}" outcome="NotExecuted" />""";

	public static string Failed(string name, string message, string stack = "at Sample.Test()")
		=> $"""
		<UnitTestResult testName="{name}" outcome="Failed"><Output><ErrorInfo><Message>{message}</Message><StackTrace>{stack}</StackTrace></ErrorInfo></Output></UnitTestResult>
		""";
}
