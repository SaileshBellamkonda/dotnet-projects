// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Exec;

/// <summary>
/// Docker-free unit tests of <see cref="ContainerLabExecResultParser"/>, using the real <c>containerlab exec --format json</c> samples captured
/// against the pinned <c>ghcr.io/srl-labs/clab:0.79.0</c> image (captured twice, independent Docker-gated runs, identical result both times) as
/// fixtures, plus edge cases the real captures never exercised.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabExecResultParserTests
{
	/// <summary>Verifies the captured successful-command sample parses into its stdout and exit code.</summary>
	[Fact]
	public void Parse_WithCapturedSuccessfulCommandSample_ReturnsCommandStdoutAndExitCode()
	{
		// Arrange
		const string stdout = """
			{
				"clab-clab-capture-0b125204-n1": [
					{
						"cmd": ["echo", "hello"],
						"return-code": 0,
						"stdout": "hello\n",
						"stderr": ""
					}
				]
			}
			""";

		// Act
		ContainerLabExecResult result = ContainerLabExecResultParser.Parse(stdout);

		// Assert
		Assert.Equal("hello\n", result.Stdout);
		Assert.Equal(string.Empty, result.Stderr);
		Assert.Equal(0, result.ExitCode);
	}

	/// <summary>Verifies the captured failing-command sample parses into its own non-zero exit code and stderr, without the parser itself throwing.</summary>
	[Fact]
	public void Parse_WithCapturedFailingCommandSample_ReturnsCommandExitCodeAndStderr()
	{
		// Arrange
		const string stdout = """
			{
				"clab-clab-capture-0b125204-n1": [
					{
						"cmd": ["ls", "/nonexistent"],
						"return-code": 1,
						"stdout": "",
						"stderr": "ls: /nonexistent: No such file or directory\n"
					}
				]
			}
			""";

		// Act
		ContainerLabExecResult result = ContainerLabExecResultParser.Parse(stdout);

		// Assert
		Assert.Equal(string.Empty, result.Stdout);
		Assert.Equal("ls: /nonexistent: No such file or directory\n", result.Stderr);
		Assert.Equal(1, result.ExitCode);
	}

	/// <summary>
	/// Verifies a command whose output is only a number parses: containerlab wrote <c>"stdout": 0</c> as a JSON number for
	/// <c>cat /proc/sys/net/ipv4/ip_forward</c> (observed live, 2026-10-09, pinned <c>ghcr.io/srl-labs/clab:0.79.0</c>), which a string-typed property rejected as
	/// <c>CLAB:Unknown</c>.
	/// </summary>
	[Theory]
	[InlineData("0", "0")]
	[InlineData("1", "1")]
	[InlineData("12.5", "12.5")]
	[InlineData("true", "true")]
	[InlineData("null", "")]
	[InlineData("\"0\\n\"", "0\n")]
	public void Parse_WithNonStringStdoutToken_ReturnsItsTextInsteadOfFailing(string stdoutToken, string expected)
	{
		// Arrange
		string stdout = "{\"clab-clab-capture-0b125204-n1\": [{\"cmd\": [\"cat\", \"/proc/sys/net/ipv4/ip_forward\"], \"return-code\": 0, \"stdout\": "
			+ stdoutToken + ", \"stderr\": \"\"}]}";

		// Act
		ContainerLabExecResult result = ContainerLabExecResultParser.Parse(stdout);

		// Assert
		Assert.Equal(expected, result.Stdout);
		Assert.Equal(string.Empty, result.Stderr);
		Assert.Equal(0, result.ExitCode);
	}

	/// <summary>Verifies a non-string stderr token is kept as raw JSON text too, and an object-shaped stdout does not fail the parse.</summary>
	[Fact]
	public void Parse_WithObjectStdoutAndNumberStderr_KeepsTheirRawJsonText()
	{
		// Arrange
		const string stdout = """
			{
				"clab-clab-capture-0b125204-n1": [
					{ "cmd": ["x"], "return-code": 2, "stdout": {"a": 1}, "stderr": 7 }
				]
			}
			""";

		// Act
		ContainerLabExecResult result = ContainerLabExecResultParser.Parse(stdout);

		// Assert
		Assert.Equal("{\"a\": 1}", result.Stdout);
		Assert.Equal("7", result.Stderr);
		Assert.Equal(2, result.ExitCode);
	}

	/// <summary>Verifies an empty-object body (zero keys) is rejected rather than guessed at.</summary>
	[Fact]
	public void Parse_WithEmptyObject_ThrowsUnknown()
	{
		// Arrange
		const string stdout = "{}";

		// Act / Assert
		ContainerLabException exception = Assert.Throws<ContainerLabException>(() => ContainerLabExecResultParser.Parse(stdout));
		Assert.Equal(ContainerLabErrorCodes.UNKNOWN, exception.Code);
	}

	/// <summary>Verifies a body with more than one node key is rejected rather than picking one arbitrarily.</summary>
	[Fact]
	public void Parse_WithMultipleKeys_ThrowsUnknown()
	{
		// Arrange
		const string stdout = """
			{
				"clab-lab-n1": [ { "cmd": ["echo", "a"], "return-code": 0, "stdout": "a\n", "stderr": "" } ],
				"clab-lab-n2": [ { "cmd": ["echo", "b"], "return-code": 0, "stdout": "b\n", "stderr": "" } ]
			}
			""";

		// Act / Assert
		ContainerLabException exception = Assert.Throws<ContainerLabException>(() => ContainerLabExecResultParser.Parse(stdout));
		Assert.Equal(ContainerLabErrorCodes.UNKNOWN, exception.Code);
	}

	/// <summary>Verifies a body whose single key maps to more than one command result is rejected rather than picking one arbitrarily.</summary>
	[Fact]
	public void Parse_WithMultipleCommandResultsForOneKey_ThrowsUnknown()
	{
		// Arrange
		const string stdout = """
			{
				"clab-lab-n1": [
					{ "cmd": ["echo", "a"], "return-code": 0, "stdout": "a\n", "stderr": "" },
					{ "cmd": ["echo", "b"], "return-code": 0, "stdout": "b\n", "stderr": "" }
				]
			}
			""";

		// Act / Assert
		ContainerLabException exception = Assert.Throws<ContainerLabException>(() => ContainerLabExecResultParser.Parse(stdout));
		Assert.Equal(ContainerLabErrorCodes.UNKNOWN, exception.Code);
	}

	/// <summary>Verifies a command result missing the required <c>return-code</c> field is rejected rather than silently treated as exit code 0.</summary>
	[Fact]
	public void Parse_WithMissingReturnCodeField_ThrowsUnknown()
	{
		// Arrange
		const string stdout = """
			{
				"clab-lab-n1": [ { "cmd": ["echo", "a"], "stdout": "a\n", "stderr": "" } ]
			}
			""";

		// Act / Assert
		ContainerLabException exception = Assert.Throws<ContainerLabException>(() => ContainerLabExecResultParser.Parse(stdout));
		Assert.Equal(ContainerLabErrorCodes.UNKNOWN, exception.Code);
	}

	/// <summary>Verifies malformed (non-JSON) output is rejected rather than crashing with an unhandled <see cref="JsonException"/>.</summary>
	[Fact]
	public void Parse_WithMalformedJson_ThrowsUnknown()
	{
		// Arrange
		const string stdout = "not json at all";

		// Act / Assert
		ContainerLabException exception = Assert.Throws<ContainerLabException>(() => ContainerLabExecResultParser.Parse(stdout));
		Assert.Equal(ContainerLabErrorCodes.UNKNOWN, exception.Code);
	}

	/// <summary>Verifies a <see langword="null"/> argument is rejected.</summary>
	[Fact]
	public void Parse_WithNullStdout_Throws() =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentNullException>(() => ContainerLabExecResultParser.Parse(null!));

	/// <summary>Verifies that unrecognized output is quoted only up to a bound in the exception message, with its total length.</summary>
	[Fact]
	public void Parse_WithAHugeUnrecognizedOutput_BoundsTheExceptionMessage()
	{
		// Arrange
		string stdout = new('x', 100_000);

		// Act / Assert
		ContainerLabException exception = Assert.Throws<ContainerLabException>(() => ContainerLabExecResultParser.Parse(stdout));
		Assert.True(exception.Message.Length < 1_000, $"The message holds {exception.Message.Length} characters.");
		Assert.Contains(new string('x', 512), exception.Message, StringComparison.Ordinal);
		Assert.Contains("100000 characters", exception.Message, StringComparison.Ordinal);
	}

}
