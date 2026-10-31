// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// A small scripted command line with the user, privileged and configuration modes, for the tests of the IOS and NX-OS descriptions.
/// </summary>
internal sealed class CiscoCliStub
{
	private readonly string _host;

	private readonly int _configHostLength;

	private bool _privileged;

	private bool _config;

	private bool _askingSecret;

	/// <summary>Initializes a new instance of the <see cref="CiscoCliStub"/> class.</summary>
	/// <param name="time">The fake clock.</param>
	/// <param name="host">The host name the prompts carry.</param>
	/// <param name="privileged">Whether the login lands in privileged mode.</param>
	/// <param name="configHostLength">The most characters of the host name a configuration prompt shows.</param>
	internal CiscoCliStub(ManualTimeProvider time, string host = "router", bool privileged = true, int configHostLength = int.MaxValue)
	{
		_host = host;
		_privileged = privileged;
		_configHostLength = configHostLength;
		Transport = TestSessions.NewTransport(time, Prompt);
		Transport.Responder = Respond;
	}

	/// <summary>Gets the transport; its own rules answer before the stub does.</summary>
	internal ScriptedDeviceTransport Transport { get; }

	/// <summary>Gets the text a command prints between its echo and the prompt.</summary>
	internal Dictionary<string, string> Replies { get; } = new(StringComparer.Ordinal);

	private string Prompt
	{
		get
		{
			if (_config)
			{
				return _host[..Math.Min(_host.Length, _configHostLength)] + "(config)#";
			}

			return _host + (_privileged ? "#" : ">");
		}
	}

	private ScriptChunk[] Respond(string write)
	{
		string line = write.TrimEnd('\n');
		if (_askingSecret)
		{
			_askingSecret = false;
			_privileged = true;
			return [new ScriptChunk("\r\n" + Prompt)];
		}

		if (line == "enable" && !_privileged)
		{
			_askingSecret = true;
			return [new ScriptChunk("enable\r\nPassword: ")];
		}

		if (line == "configure terminal")
		{
			_config = true;
		}
		else if (line == "end")
		{
			_config = false;
		}

		return [new ScriptChunk(line + "\r\n" + Replies.GetValueOrDefault(line, string.Empty) + Prompt)];
	}
}
