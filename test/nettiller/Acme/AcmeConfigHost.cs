// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// A container of the Acme package over a scripted device that prints a configuration, so that a test reads what a client makes of it: the snapshot with its hash and its masked text, and the normalizer of the container.
/// </summary>
/// <remarks>
/// <para>
/// The host is written against the public surface only (the session factory, the transport and the client of NetTiller.Core). It registers the drivers it is given on top of the default drivers, so a test builds one host with the Acme package
/// (<see cref="AcmeConfigData.AddAcmeDrivers"/>) and another with the Acme driver alone, and compares what the two make of the same text.
/// </para>
/// </remarks>
internal sealed class AcmeConfigHost : IAsyncDisposable
{
	/// <summary>The command that the client types to read the configuration.</summary>
	internal const string COMMAND = "show running-config";

	private const string HOST = "acme.example.com";

	private readonly ManualTimeProvider _time = new();

	private readonly ServiceProvider _provider;

	private string _text = string.Empty;

	/// <summary>Initializes a new instance of the <see cref="AcmeConfigHost"/> class.</summary>
	/// <param name="drivers">Adds the drivers of the host to the drivers scope, after the default drivers.</param>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	internal AcmeConfigHost(Action<IDriversBuilder> drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IDeviceSessionFactory>(new ConfigSessionFactory(this));
		_ = services.AddSingleton(TransportDescriptor.ForSshLike());
		_ = services.AddNetTillerWithDefaultDrivers(static options =>
		{
			options.DeviceType = AcmePlatform.NAME;
			options.Username = "netops";
			options.Password = "pw";
			options.Port = 22;
		}).ConfigureDrivers(drivers);
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Gets the normalizer that the container hands to the client.</summary>
	/// <value>The normalizer of the container of the host.</value>
	internal ConfigNormalizer Normalizer => _provider.GetRequiredService<ConfigNormalizer>();

	/// <summary>Reads the configuration of the device, which prints the text it is given.</summary>
	/// <param name="text">The configuration the device prints.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the read.</param>
	/// <returns>The snapshot the client made of the text.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	internal Task<ConfigSnapshot> ReadAsync(string text, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(text);

		_text = text;
		return _provider.GetRequiredService<INetTillerClient>().GetConfigAsync(new DeviceTarget(HOST), ConfigSource.Running, new ConfigRetrievalOptions { Command = COMMAND }, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _provider.DisposeAsync();

	// The session that is created over the device owns it and disposes it with the session.
	private ConfigDevice CreateDevice() => new ConfigDevice(_time, _text);

	private sealed class ConfigSessionFactory(AcmeConfigHost host) : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(options);

			return DeviceSession.CreateAsync(host.CreateDevice(), options, cancellationToken);
		}
	}

	private sealed class ConfigDevice : IDeviceTransport
	{
		private const string PROMPT = "acme#";

		private readonly ManualTimeProvider _time;

		private readonly string _config;

		private readonly StringBuilder _output = new();

		private bool _disposed;

		internal ConfigDevice(ManualTimeProvider time, string config)
		{
			_time = time;
			_config = config;
			_ = _output.Append("Welcome\r\n").Append(PROMPT);
		}

		public bool IsAlive => !_disposed;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(data);

			string line = data.TrimEnd('\r', '\n');
			if (line.Length > 0)
			{
				_ = _output.Append(line).Append("\r\n");
			}

			if (string.Equals(line, COMMAND, StringComparison.Ordinal))
			{
				_ = _output.Append(_config).Append("\r\n");
			}

			_ = _output.Append(PROMPT);
			return ValueTask.CompletedTask;
		}

		public string ReadAvailable()
		{
			string text = _output.ToString();
			_ = _output.Clear();
			return text;
		}

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (_output.Length > 0)
			{
				return ValueTask.FromResult(true);
			}

			_time.Advance(timeout < TimeSpan.Zero ? TimeSpan.FromHours(1) : timeout);
			return ValueTask.FromResult(false);
		}

		public ValueTask DisposeAsync()
		{
			_disposed = true;
			return ValueTask.CompletedTask;
		}
	}
}
