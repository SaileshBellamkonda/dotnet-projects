// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;
using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Scripted devices with no platform behind them, for the scenarios that look at the SSH carrier and not at a driver: the device prints a prompt, answers the lines a scenario names with text of its own, and closes the channel
/// on the line a scenario says ends the session.
/// </summary>
internal static class RawDevices
{
	/// <summary>The prompt the device prints when the session starts and after each answer.</summary>
	internal const string PROMPT = "raw> ";

	/// <summary>Creates a device whose behaviour on each line is decided by a rule.</summary>
	/// <param name="rule">Decides what the device does with a line (without its line terminator): <see langword="null"/> echoes the line and prints the prompt, an answer prints its text after the echo.</param>
	/// <returns>A device whose transport plays the rule.</returns>
	internal static ScriptedDevice Create(Func<string, Answer?> rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		StrongBox<bool> loggedOut = new(false);
		return new ScriptedDevice(
			time =>
			{
				ScriptedDeviceTransport transport = new(time, PROMPT);
				transport.Responder = write =>
				{
					string line = write.TrimEnd('\r', '\n');
					Answer? answer = rule(line);
					if (answer is null)
					{
						return null;
					}

					if (answer.Close)
					{
						loggedOut.Value = true;
						transport.Close();
						return [new ScriptChunk(line + "\r\n" + answer.Text)];
					}

					return [new ScriptChunk(line + "\r\n" + answer.Text + PROMPT)];
				};
				_ = transport.Emit(PROMPT);
				return transport;
			},
			static () => [],
			static () => [],
			static () => [],
			static () => 0,
			() => loggedOut.Value,
			new Dictionary<string, string[]>(StringComparer.Ordinal),
			null);
	}

	/// <summary>What a device says to one line.</summary>
	/// <param name="Text">The text printed after the echo of the line.</param>
	/// <param name="Close">Whether the device closes the channel right after the text, without a prompt.</param>
	internal sealed record Answer(string Text, bool Close = false);
}
