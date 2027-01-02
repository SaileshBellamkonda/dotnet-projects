// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Checks the values that go into a replay command.
/// </summary>
/// <remarks>
/// They come from tests and their reports, and a shell runs the command.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
internal static partial class ReplayArguments
{
	private const int TIMEOUT_MILLISECONDS = 1000;

	/// <summary>
	/// Determines whether a name is a test method that can be put into a command as it is.
	/// </summary>
	public static bool IsTestMethod(string name) => MethodName().IsMatch(name);

	/// <summary>
	/// Determines whether a name is a test class filter that can be put into a command as it is.
	/// </summary>
	public static bool IsTestClass(string name) => ClassName().IsMatch(name);

	/// <summary>
	/// Gets a path bare or in double quotes, so that the command reads the same to a POSIX shell, cmd and PowerShell, or
	/// <see langword="null"/> when it cannot be written that way.
	/// </summary>
	public static string? Quote(string path)
	{
		if (PlainPath().IsMatch(path))
		{
			return path;
		}

		return QuotablePath().IsMatch(path) ? "\"" + path + "\"" : null;
	}

	[GeneratedRegex(@"^\w+([.+]\w+)*\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TIMEOUT_MILLISECONDS)]
	private static partial Regex MethodName();

	[GeneratedRegex(@"^[\w*][\w.+`*]*\z", RegexOptions.CultureInvariant, TIMEOUT_MILLISECONDS)]
	private static partial Regex ClassName();

	[GeneratedRegex(@"^[\w./\\:][\w./\\:+-]*\z", RegexOptions.CultureInvariant, TIMEOUT_MILLISECONDS)]
	private static partial Regex PlainPath();

	// Without the characters that a shell still reads inside double quotes.
	[GeneratedRegex(@"^[\w ./\\:+\-()\[\]{}&',;=@#~]+\z", RegexOptions.CultureInvariant, TIMEOUT_MILLISECONDS)]
	private static partial Regex QuotablePath();
}
