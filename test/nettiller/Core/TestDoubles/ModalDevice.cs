// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A scripted device with three modes (user, privileged, configuration) that answers like a network operating system: it echoes what it is sent, asks for the enable
/// secret, and refuses what a mode does not allow.
/// </summary>
/// <remarks>
/// <para>
/// The device has no platform behind it; the tests pair it with a descriptor of their own (or one from <see cref="Contracts.VendorDescriptors"/>) whose commands are
/// <c>enable</c>, <c>disable</c>, <c>configure terminal</c>, <c>end</c>, and <c>exit</c>. The prompt is the host name plus the terminator of the mode.
/// </para>
/// </remarks>
internal sealed class ModalDevice
{
	/// <summary>The line the device prints when it refuses a line.</summary>
	internal const string REJECTION = "% Invalid input detected at '^' marker.";

	private readonly string _host;

	private readonly Dictionary<string, string[]> _replies = new(StringComparer.Ordinal);

	private bool _asked;

	/// <summary>Initializes a new instance of the <see cref="ModalDevice"/> class.</summary>
	/// <param name="time">The fake clock.</param>
	/// <param name="mode">The mode the device is in when the session connects.</param>
	/// <param name="host">The host name in the prompt.</param>
	/// <param name="secret">The enable secret the device accepts.</param>
	internal ModalDevice(ManualTimeProvider time, PlatformMode mode = PlatformMode.User, string host = "router", string secret = TestSessions.SECRET)
	{
		_host = host;
		Secret = secret;
		Mode = mode;
		Transport = new ScriptedDeviceTransport(time, Prompt) { Responder = Respond };
		_ = Transport.Emit("Welcome\r\n" + Prompt);
	}

	/// <summary>Gets the transport to give to the session.</summary>
	internal ScriptedDeviceTransport Transport { get; }

	/// <summary>Gets the mode the device is in.</summary>
	internal PlatformMode Mode { get; private set; }

	/// <summary>Gets the enable secret the device accepts.</summary>
	internal string Secret { get; }

	/// <summary>Gets how many secrets the device has been given.</summary>
	internal int SecretsTyped { get; private set; }

	/// <summary>Gets or sets a value indicating whether a privileged mode needs a secret.</summary>
	internal bool RequiresSecret { get; set; } = true;

	/// <summary>Gets the prompt of the current mode.</summary>
	internal string Prompt => Mode switch
	{
		PlatformMode.Enable => _host + "#",
		PlatformMode.Config => _host + "(config)#",
		_ => _host + ">",
	};

	/// <summary>Teaches the device a command that prints some lines.</summary>
	/// <param name="command">The command without its line ending.</param>
	/// <param name="lines">The lines it prints.</param>
	/// <returns>This device.</returns>
	internal ModalDevice Show(string command, params ReadOnlySpan<string> lines)
	{
		_replies[command] = [.. lines];
		return this;
	}

	private static ScriptChunk[] Chunk(string text) => [new ScriptChunk(text)];

	private ScriptChunk[] Respond(string write)
	{
		string line = write.TrimEnd('\r', '\n');

		if (_asked)
		{
			// Ctrl-C leaves the question, so it is no answer to it.
			if (line == "\u0003")
			{
				_asked = false;
				return Chunk("^C\r\n" + Prompt);
			}

			SecretsTyped++;
			if (line == Secret)
			{
				_asked = false;
				Mode = PlatformMode.Enable;
				return Chunk("\r\n" + Prompt);
			}

			return Chunk("\r\n% Access denied\r\nPassword: ");
		}

		string echo = line + "\r\n";
		if (_replies.TryGetValue(line, out string[]? lines))
		{
			return Chunk(echo + string.Concat(lines.Select(static text => text + "\r\n")) + Prompt);
		}

		switch (line)
		{
			case "enable" when Mode == PlatformMode.User && RequiresSecret:
				_asked = true;
				return Chunk(echo + "Password: ");
			case "enable" when Mode == PlatformMode.User:
				Mode = PlatformMode.Enable;
				break;
			case "disable" when Mode == PlatformMode.Enable:
				Mode = PlatformMode.User;
				break;
			case "configure terminal" when Mode == PlatformMode.Enable:
				Mode = PlatformMode.Config;
				return Chunk(echo + "Enter configuration commands, one per line.  End with CNTL/Z.\r\n" + Prompt);
			case "end" or "exit" when Mode == PlatformMode.Config:
				Mode = PlatformMode.Enable;
				break;
			case "configure terminal" or "end" or "disable" or "enable":
				return Chunk(echo + REJECTION + "\r\n" + Prompt);
			default:
				if (line.StartsWith("bad ", StringComparison.Ordinal))
				{
					return Chunk(echo + REJECTION + "\r\n" + Prompt);
				}

				break;
		}

		return Chunk(echo + Prompt);
	}
}
