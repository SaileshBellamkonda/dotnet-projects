// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Tests for <see cref="CommandOutput"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandOutputTests
{
	[Fact]
	public void WriteJson_LongValue_IsOneUnwrappedLine()
	{
		using StringWriter output = new();
		using StringWriter error = new();
		string value = new('a', 500);

		new CommandOutput(output, error).WriteJson(value, (JsonTypeInfo<string>)JsonSerializerOptions.Default.GetTypeInfo(typeof(string)));

		Assert.Equal("\"" + value + "\"" + Environment.NewLine, output.ToString());
		Assert.Empty(error.ToString());
	}

	[Fact]
	public void WriteError_Message_GoesToTheErrorStream()
	{
		using StringWriter output = new();
		using StringWriter error = new();

		new CommandOutput(output, error).WriteError("broken");

		Assert.Empty(output.ToString());
		Assert.Equal("agentdotnet: broken" + Environment.NewLine, error.ToString());
	}
}
