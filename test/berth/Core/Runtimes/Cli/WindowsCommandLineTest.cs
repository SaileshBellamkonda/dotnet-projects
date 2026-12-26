#nullable enable

using System;

using GoldBull.Berth.Runtimes.Cli;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Cli;

/// <summary>
/// Covers the quoting of a Windows command line, by which a program reads back the arguments it was given and no other.
/// </summary>
public sealed class WindowsCommandLineTest
{
	/// <summary>
	/// An argument is quoted when it must be, and nothing in it ends the quoting.
	/// </summary>
	/// <param name="argument">The argument.</param>
	/// <param name="expected">The argument on the command line.</param>
	[Theory]
	[InlineData("", "\"\"")]
	[InlineData("plain", "plain")]
	[InlineData("id:/\u65e5\u672c", "id:/\u65e5\u672c")]
	[InlineData("a b", "\"a b\"")]
	[InlineData("a\tb", "\"a\tb\"")]
	[InlineData("a\nb", "\"a\nb\"")]
	[InlineData("a\"b", "\"a\\\"b\"")]
	[InlineData("\" --rm \"", "\"\\\" --rm \\\"\"")]
	[InlineData(@"a\b\", @"a\b\")]
	[InlineData(@"c:\d x\", @"""c:\d x\\""")]
	[InlineData(@"c:\d x\\", @"""c:\d x\\\\""")]
	[InlineData(@"a\b c", @"""a\b c""")]
	[InlineData("a\\\\\"b", "\"a\\\\\\\\\\\"b\"")]
	[InlineData("& del x | more > %PATH% ^", "\"& del x | more > %PATH% ^\"")]
	public void ArgumentsAreQuoted(string argument, string expected)
		=> Assert.Equal("\"wslc\" " + expected, WindowsCommandLine.Build("wslc", [argument]));

	/// <summary>
	/// The executable is quoted and the arguments follow in order.
	/// </summary>
	[Fact]
	public void ExecutableAndArgumentsAreSeparated()
		=> Assert.Equal(@"""C:\Program Files\WSL\wslc.exe"" cp - ""id:/a b""", WindowsCommandLine.Build(@"C:\Program Files\WSL\wslc.exe", ["cp", "-", "id:/a b"]));

	/// <summary>
	/// What a command line cannot carry is refused.
	/// </summary>
	/// <param name="fileName">The executable.</param>
	/// <param name="argument">The argument.</param>
	[Theory]
	[InlineData("", "a")]
	[InlineData("a\" b", "a")]
	[InlineData("a\0b", "a")]
	[InlineData("wslc", "a\0b")]
	public void UnsafeValuesAreRefused(string fileName, string argument)
		=> Assert.ThrowsAny<ArgumentException>(() => WindowsCommandLine.Build(fileName, [argument]));
}
