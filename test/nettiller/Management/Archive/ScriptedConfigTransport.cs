// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// A transport to a scripted IOS device, for tests that need the real client. It echoes every line and prints the prompt, and answers the configuration command with a given
/// reply, after which it can close the channel. Time is the fake clock: waiting for data advances it.
/// </summary>
internal sealed class ScriptedConfigTransport(ManualTimeProvider time, string configurationReply, bool closeAfterReply) : IDeviceTransport, IDeviceTransportFactory
{
	/// <summary>The prompt of the device.</summary>
	public const string PROMPT = "edge-1#";

	private readonly StringBuilder _readable = new("\r\n" + PROMPT);

	private bool _closed;

	/// <summary>Gets or sets what the next configuration command is answered with.</summary>
	public string ConfigurationReply { get; set; } = configurationReply;

	/// <summary>Gets the lines the client wrote, in order.</summary>
	public List<string> Writes { get; } = [];

	/// <inheritdoc/>
	public string Name => FakeDeviceProtocol.KEY;

	/// <inheritdoc/>
	public bool IsAlive => !_closed;

	/// <inheritdoc/>
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IDeviceTransport>(this);

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		if (_closed)
		{
			throw new IOException("The scripted device closed the channel.");
		}

		string line = data.TrimEnd('\r', '\n');
		Writes.Add(line);
		if (line.StartsWith("show running-config", StringComparison.Ordinal))
		{
			_ = _readable.Append(line).Append("\r\n").Append(ConfigurationReply);
			_closed = closeAfterReply;
		}
		else
		{
			_ = _readable.Append(line).Append("\r\n").Append(PROMPT);
		}

		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		string text = _readable.ToString();
		_ = _readable.Clear();
		return text;
	}

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (_readable.Length > 0)
		{
			return ValueTask.FromResult(true);
		}

		if (IsAlive)
		{
			time.Advance(timeout < TimeSpan.Zero ? TimeSpan.FromHours(1) : timeout);
		}

		return ValueTask.FromResult(false);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
