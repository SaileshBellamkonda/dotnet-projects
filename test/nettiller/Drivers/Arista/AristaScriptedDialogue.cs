// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// A scripted login dialogue for the Arista tests: the device prints a fixed sequence of texts, each one when the session writes something to the one before it, and hands every later
/// write to the scripted EOS device.
/// </summary>
/// <remarks>
/// The first text is printed at once. The text <see cref="SILENCE"/> plays a device that stays silent from then on, whatever the session writes. When the other texts are used up, the
/// dialogue is over and the scripted device answers as usual.
/// </remarks>
internal sealed class AristaScriptedDialogue
{
	/// <summary>The prompt of the privileged mode of the scripted device as it prints it after a line break.</summary>
	public const string PROMPT = "\r\narista1#";

	/// <summary>The text of a stage after which the device prints nothing any more.</summary>
	public const string SILENCE = "<silence>";

	private readonly (string Text, TimeSpan Delay)[] _stages;

	private readonly Func<string, IReadOnlyList<ScriptChunk>?> _device;

	private int _next = 1;

	private bool _silent;

	private AristaScriptedDialogue((string Text, TimeSpan Delay)[] stages, Func<string, IReadOnlyList<ScriptChunk>?> device)
	{
		_stages = stages;
		_device = device;
	}

	/// <summary>Creates a text for a dialogue that is printed after a delay.</summary>
	/// <param name="text">What the device prints.</param>
	/// <param name="seconds">The time between the write that causes it and the text.</param>
	/// <returns>The stage.</returns>
	public static (string Text, TimeSpan Delay) After(string text, double seconds) => (text, TimeSpan.FromSeconds(seconds));

	/// <summary>Creates a text for a dialogue that is printed at once.</summary>
	/// <param name="text">What the device prints.</param>
	/// <returns>The stage.</returns>
	public static (string Text, TimeSpan Delay) Say(string text) => (text, TimeSpan.Zero);

	/// <summary>Attaches a scripted device whose first texts are the given dialogue.</summary>
	/// <param name="time">The fake clock.</param>
	/// <param name="device">The scripted device that answers once the dialogue is over.</param>
	/// <param name="stages">The texts of the dialogue, in order.</param>
	/// <returns>The transport.</returns>
	public static ScriptedDeviceTransport Attach(ManualTimeProvider time, EosScript device, params (string Text, TimeSpan Delay)[] stages)
	{
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(stages);

		ScriptedDeviceTransport transport = device.Attach(time);
		_ = transport.ReadAvailable();
		AristaScriptedDialogue dialogue = new(stages, transport.Responder!);
		transport.Responder = dialogue.Respond;
		transport.EmitAfter(stages[0].Delay, stages[0].Text);
		return transport;
	}

	private IReadOnlyList<ScriptChunk>? Respond(string data)
	{
		if (_silent)
		{
			return [];
		}

		if (_next >= _stages.Length)
		{
			return _device(data);
		}

		(string text, TimeSpan delay) = _stages[_next++];
		_silent = text == SILENCE;
		return _silent ? [] : [new ScriptChunk(text, delay)];
	}
}
