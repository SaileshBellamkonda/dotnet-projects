// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Writes the results of a command, and the messages about the tool itself.
/// </summary>
/// <remarks>
/// Results bypass Spectre.Console, which would wrap long lines and read square brackets as markup.
/// </remarks>
/// <param name="output">The stream of the results.</param>
/// <param name="error">The stream of the messages about the tool.</param>
internal sealed class CommandOutput(TextWriter output, TextWriter error)
{
	/// <summary>
	/// Writes a result as one JSON document.
	/// </summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="value">The result.</param>
	/// <param name="typeInfo">The serialization metadata of <typeparamref name="T"/>.</param>
	public void WriteJson<T>(T value, JsonTypeInfo<T> typeInfo) => output.WriteLine(JsonSerializer.Serialize(value, typeInfo));

	/// <summary>
	/// Writes one line of a result in its compact form.
	/// </summary>
	/// <param name="line">The line.</param>
	public void WriteLine(string line) => output.WriteLine(line);

	/// <summary>
	/// Writes a message about the tool, which is not part of a result.
	/// </summary>
	/// <param name="message">The message.</param>
	public void WriteError(string message) => error.WriteLine("agentdotnet: " + message);
}
