// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// A Junos device for the tests of the login: it starts at the CLI or in a shell, echoes what is typed, and becomes ready for input only after a delay.
/// </summary>
internal sealed class JunosLoginDevice
{
	public const string CLI_PROMPT = "{master:0}\r\nadmin@router> ";

	public const string CONFIG_PROMPT = "{master:0}[edit]\r\nroot@router# ";

	private readonly TimeSpan _readyAt;

	private bool _config;

	public JunosLoginDevice(string? shellPrompt = null, TimeSpan readyAt = default)
	{
		Time = new ManualTimeProvider();
		Transport = TestSessions.NewTransport(Time);
		Transport.Responder = Answer;
		ShellPrompt = shellPrompt;
		_readyAt = readyAt;
	}

	public ManualTimeProvider Time { get; }

	public ScriptedDeviceTransport Transport { get; }

	/// <summary>Gets or sets the prompt of the shell the device is in; <see langword="null"/> at the CLI.</summary>
	public string? ShellPrompt { get; set; }

	/// <summary>Gets the replies to commands, by command; a command without one prints nothing.</summary>
	public Dictionary<string, string> Replies { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets or sets whether <c>cli</c> is echoed.</summary>
	public bool EchoesCli { get; set; } = true;

	/// <summary>Gets the lines that were written, without their line ends; an Enter alone is the empty string.</summary>
	public IEnumerable<string> Lines => Transport.Writes.Select(static write => write.TrimEnd('\r', '\n'));

	private string Prompt => ShellPrompt ?? (_config ? CONFIG_PROMPT : CLI_PROMPT);

	public Task<DeviceSession> OpenAsync(TimeSpan? readTimeout = null, bool? verifyEcho = null) =>
		TestSessions.OpenAsync(Transport, TestSessions.Options("juniper_junos", Time, readTimeout: readTimeout, verifyCommandEchoOverride: verifyEcho));

	/// <summary>Opens a session that buffers no more than the given number of characters.</summary>
	public Task<DeviceSession> OpenWithOutputLimitAsync(int limit) =>
		DeviceSession.CreateAsync(
			Transport,
			new DeviceConnectionOptions
			{
				Host = "device.example.com",
				Port = 22,
				DeviceType = "juniper_junos",
				Username = "netops",
				Password = TestSessions.PASSWORD,
				TimeProvider = Time,
				DriverRegistry = AllDrivers.Registry,
				Transport = TransportDescriptor.ForSshLike(),
				MaxBufferedOutputLength = limit,
			},
			TestSessions.Token);

	private IReadOnlyList<ScriptChunk> Answer(string write)
	{
		string line = write.TrimEnd('\r', '\n');
		TimeSpan delay = _readyAt > Time.Elapsed ? _readyAt - Time.Elapsed : TimeSpan.Zero;
		string echo = line == "cli" && !EchoesCli ? string.Empty : line;
		string reply = Replies.GetValueOrDefault(line, string.Empty);

		if (line == "cli" && ShellPrompt is not null)
		{
			ShellPrompt = null;
		}
		else if (line == "start shell sh" && ShellPrompt is null)
		{
			ShellPrompt = "sh-5.1$ ";
		}
		else if (line == "exit" && ShellPrompt is not null)
		{
			ShellPrompt = null;
		}
		else if (line == "exit")
		{
			Transport.Close();
			return [new ScriptChunk(echo + "\r\n", delay)];
		}
		else if (line == "configure")
		{
			_config = true;
			reply = "Entering configuration mode\r\n";
		}
		else if (line.EndsWith("and-quit", StringComparison.Ordinal) || line == "exit configuration-mode")
		{
			_config = false;
		}

		return [new ScriptChunk(echo + "\r\n" + reply + Prompt, delay)];
	}
}
