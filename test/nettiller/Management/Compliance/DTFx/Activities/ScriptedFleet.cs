// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// The scripted devices of one credential domain: Cisco IOS devices at a privileged prompt that answer
/// <c>show running-config</c>. It keeps every session that was opened and every line that was sent, so that a test can
/// say which devices were reached, with which user and with which commands.
/// </summary>
internal sealed class ScriptedFleet(TimeProvider time) : IDeviceTransportFactory
{
	private const string PROMPT = "router#";

	private readonly Lock _gate = new();

	private readonly Dictionary<string, string> _configurations = new(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> _refused = new(StringComparer.OrdinalIgnoreCase);

	private readonly List<(string Host, string? Username)> _sessions = [];

	private readonly List<string> _writes = [];

	/// <inheritdoc/>
	public string Name => FakeDeviceProtocol.KEY;

	/// <summary>Gets the configuration that a device shows when the test gave it none of its own.</summary>
	public string DefaultConfiguration { get; set; } = SampleConfiguration.TEXT;

	/// <summary>Gets the sessions that were opened, each with its host and user.</summary>
	public IReadOnlyList<(string Host, string? Username)> Sessions
	{
		get
		{
			lock (_gate)
			{
				return [.. _sessions];
			}
		}
	}

	/// <summary>Gets the lines that were sent to any device, without their line ends.</summary>
	public IReadOnlyList<string> Writes
	{
		get
		{
			lock (_gate)
			{
				return [.. _writes];
			}
		}
	}

	/// <summary>Changes the configuration that one device shows from now on.</summary>
	public void Configure(string host, string configuration)
	{
		lock (_gate)
		{
			_configurations[host] = configuration;
		}
	}

	/// <summary>Makes one device refuse every connection from now on.</summary>
	public void Refuse(string host)
	{
		lock (_gate)
		{
			_ = _refused.Add(host);
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_gate)
		{
			_sessions.Add((request.Host, request.Username));
			if (_refused.Contains(request.Host))
			{
				return ValueTask.FromException<IDeviceTransport>(new DeviceConnectionException("The scripted device refuses the connection."));
			}
		}

		return ValueTask.FromResult<IDeviceTransport>(new Transport(this, time, request.Host));
	}

	private string Answer(string host, string line)
	{
		lock (_gate)
		{
			_writes.Add(line);
			if (!line.StartsWith("show running-config", StringComparison.Ordinal))
			{
				return line + "\r\n" + PROMPT;
			}

			return line + "\r\n" + _configurations.GetValueOrDefault(host, DefaultConfiguration) + PROMPT;
		}
	}

	private sealed class Transport(ScriptedFleet fleet, TimeProvider clock, string host) : IDeviceTransport
	{
		private readonly StringBuilder _readable = new("\r\n" + PROMPT);

		private bool _disposed;

		public bool IsAlive => !_disposed;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
		{
			_ = _readable.Append(fleet.Answer(host, data.TrimEnd('\r', '\n')));
			return ValueTask.CompletedTask;
		}

		public string ReadAvailable()
		{
			string text = _readable.ToString();
			_ = _readable.Clear();
			return text;
		}

		public async ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (_readable.Length > 0)
			{
				return true;
			}

			// Nothing more is coming: a manual clock is moved past the wait, a real one is waited on.
			if (clock is ManualTimeProvider manual)
			{
				manual.Advance(timeout < TimeSpan.Zero ? TimeSpan.FromHours(1) : timeout);
			}
			else
			{
				await Task.Delay(timeout, clock, cancellationToken).ConfigureAwait(false);
			}

			return false;
		}

		public ValueTask DisposeAsync()
		{
			_disposed = true;
			return ValueTask.CompletedTask;
		}
	}
}
