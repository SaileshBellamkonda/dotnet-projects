// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.AgentDotNet.Execution.Hooks;

/// <summary>
/// What Claude Code writes to the standard input of a Stop hook, as far as the hook needs it.
/// </summary>
/// <param name="StopHookActive">Whether Claude Code already continues because of a Stop hook; a hook must not block then.</param>
/// <param name="Directory">The current folder of the session, or <see langword="null"/> when the input names none.</param>
public sealed record StopHookInput(bool StopHookActive, string? Directory);

/// <summary>
/// The input and output of a Claude Code Stop hook.
/// </summary>
/// <remarks>
/// Fields and exit codes from https://code.claude.com/docs/en/hooks, read 2027-01-01: the input holds
/// <c>stop_hook_active</c> and <c>cwd</c>; with exit code 0 the output <c>decision: "block"</c> and <c>reason</c> keeps
/// Claude working, and <c>systemMessage</c> tells the user without blocking. Exit code 2 blocks too, so a hook that
/// cannot run must end with another code.
/// </remarks>
public static class StopHook
{
	private const int MAX_TEXT = 8000;

	/// <summary>
	/// Reads the input of a Stop hook.
	/// </summary>
	/// <param name="json">The text of the standard input.</param>
	/// <returns>The input, or <see langword="null"/> when the text is not a JSON object.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is <see langword="null"/>.</exception>
	public static StopHookInput? Parse(string json)
	{
		ArgumentNullException.ThrowIfNull(json);
		try
		{
			using JsonDocument document = JsonDocument.Parse(json);
			JsonElement root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
			{
				return null;
			}

			bool active = root.TryGetProperty("stop_hook_active", out JsonElement guard) && guard.ValueKind == JsonValueKind.True;
			string? directory = root.TryGetProperty("cwd", out JsonElement cwd) && cwd.ValueKind == JsonValueKind.String ? cwd.GetString() : null;
			return new StopHookInput(active, string.IsNullOrWhiteSpace(directory) ? null : directory);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	/// <summary>
	/// Gets the output that keeps Claude working.
	/// </summary>
	/// <param name="reason">What is wrong; cut after 8000 characters.</param>
	/// <returns>One line of JSON.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="reason"/> is <see langword="null"/>.</exception>
	public static string Block(string reason) => Write(("decision", "block"), ("reason", Cap(reason)));

	/// <summary>
	/// Gets the output that tells the user something and lets Claude stop.
	/// </summary>
	/// <param name="message">The message; cut after 8000 characters.</param>
	/// <returns>One line of JSON.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="message"/> is <see langword="null"/>.</exception>
	public static string Notify(string message) => Write(("systemMessage", Cap(message)));

	private static string Cap(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		if (text.Length <= MAX_TEXT)
		{
			return text;
		}

		int end = char.IsHighSurrogate(text[MAX_TEXT - 1]) ? MAX_TEXT - 1 : MAX_TEXT;
		return text[..end] + "\n(cut)";
	}

	private static string Write(params ReadOnlySpan<(string Name, string Value)> properties)
	{
		using MemoryStream stream = new();
		using (Utf8JsonWriter writer = new(stream))
		{
			writer.WriteStartObject();
			foreach ((string name, string value) in properties)
			{
				writer.WriteString(name, value);
			}

			writer.WriteEndObject();
		}

		return Encoding.UTF8.GetString(stream.ToArray());
	}
}
