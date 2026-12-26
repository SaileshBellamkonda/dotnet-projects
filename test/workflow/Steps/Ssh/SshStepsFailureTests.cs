// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Sockets;

using GoldBull.Workflow.Steps.Ssh.Internal;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Proves how the SSH and SFTP steps refuse bad requests and configuration, and how they report a connection that fails.
/// </summary>
/// <remarks>
/// The target of the connection tests is a loopback listener that closes every connection at once, so no SSH server is needed.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshStepsFailureTests
{
	private const string COMMAND = "command";
	private const string SCRIPT = "script";
	private const string INLINE_UPLOAD = "inline upload";
	private const string LOCAL_UPLOAD = "local upload";
	private const string INLINE_DOWNLOAD = "inline download";
	private const string LOCAL_DOWNLOAD = "local download";
	private const string PROBE = "probe";

	/// <summary>
	/// Verifies that a failed connection is a step failure that keeps the cause, is logged once, and is counted as one run and
	/// one failure that is no longer active.
	/// </summary>
	/// <param name="step">The step to run.</param>
	/// <param name="metric">The metric prefix of the step.</param>
	[Theory]
	[InlineData(COMMAND, "step.ssh.execute_command")]
	[InlineData(SCRIPT, "step.ssh.execute_script")]
	[InlineData(INLINE_UPLOAD, "step.sftp.upload")]
	[InlineData(LOCAL_UPLOAD, "step.sftp.upload")]
	[InlineData(INLINE_DOWNLOAD, "step.sftp.download")]
	[InlineData(LOCAL_DOWNLOAD, "step.sftp.download")]
	public async Task Step_ConnectionFails_FailsWithTheCauseAndCountsIt(string step, string metric)
	{
		using ClosingServer server = new();
		using RecordingMeterFactory meters = new();
		RecordingLogger<SshSteps> sshLogger = new();
		RecordingLogger<SftpSteps> sftpLogger = new();
		DirectoryInfo directory = Directory.CreateTempSubdirectory("ssh-steps-failure-");
		try
		{
			SshOptions options = Options(server.Port);
			options.AllowedLocalRoots.Add(directory.FullName);
			await File.WriteAllTextAsync(Path.Combine(directory.FullName, "upload.txt"), "content", TestContext.Current.CancellationToken).ConfigureAwait(true);
			SshSteps ssh = new(options, sshLogger, meters);
			SftpSteps sftp = new(options, sftpLogger, meters);

			StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
				() => RunAsync(step, ssh, sftp, directory.FullName, TestContext.Current.CancellationToken)).ConfigureAwait(true);

			Assert.NotNull(thrown.InnerException);
			Assert.Equal(thrown.InnerException.Message, thrown.Message);
			Assert.Same(thrown.InnerException, Assert.Single(sshLogger.Exceptions.Concat(sftpLogger.Exceptions)));
			Assert.Equal(1, meters.Total($"{metric}.runs"));
			Assert.Equal(1, meters.Total($"{metric}.failures"));
			Assert.Equal(0, meters.Total($"{metric}.active"));
			Assert.Equal(1, meters.Count($"{metric}.duration"));
			Assert.Equal(0, meters.Count($"{metric}.bytes"));
			Assert.False(File.Exists(Path.Combine(directory.FullName, "download.txt")));
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	/// <summary>Verifies that a probe reports a failed connection as a result that names the target it tried.</summary>
	/// <param name="overridden">Whether the request names the port itself.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TestConnectionV1Async_ConnectionFails_ReportsTheTargetAndTheError(bool overridden)
	{
		using ClosingServer server = new();
		using RecordingMeterFactory meters = new();
		RecordingLogger<SshSteps> logger = new();
		SshOptions options = Options(overridden ? 22 : server.Port);
		options.AllowRequestConnectionOverride = overridden;
		SshSteps steps = new(options, logger, meters);
		SshConnectivityRequestV1 request = new(overridden ? new SshConnectionOverrideV1(Port: server.Port) : null);

		SshConnectivityResultV1 result = await steps.TestConnectionV1Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.False(result.Connected);
		Assert.Equal("127.0.0.1", result.Host);
		Assert.Equal(server.Port, result.Port);
		Assert.Equal(Assert.Single(logger.Exceptions).Message, result.Error);
		Assert.Equal(1, meters.Total("step.ssh.test_connection.failures"));
		Assert.Equal(0, meters.Total("step.ssh.test_connection.active"));
	}

	/// <summary>Verifies that missing configuration fails every step, the probe included, and is never a connectivity result.</summary>
	/// <param name="step">The step to run.</param>
	/// <param name="metric">The metric prefix of the step.</param>
	[Theory]
	[InlineData(COMMAND, "step.ssh.execute_command")]
	[InlineData(SCRIPT, "step.ssh.execute_script")]
	[InlineData(PROBE, "step.ssh.test_connection")]
	[InlineData(INLINE_UPLOAD, "step.sftp.upload")]
	[InlineData(INLINE_DOWNLOAD, "step.sftp.download")]
	public async Task Step_NoHostConfigured_FailsAndCountsIt(string step, string metric)
	{
		using RecordingMeterFactory meters = new();
		SshOptions options = new();
		SshSteps ssh = new(options, logger: null, meters);
		SftpSteps sftp = new(options, logger: null, meters);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => RunAsync(step, ssh, sftp, Path.GetTempPath(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.StartsWith("SSH host is not configured.", thrown.Message, StringComparison.Ordinal);
		Assert.Equal(1, meters.Total($"{metric}.failures"));
		Assert.Equal(0, meters.Total($"{metric}.active"));
	}

	/// <summary>Verifies that a command or script with nothing to run is refused at once.</summary>
	[Fact]
	public void SshStep_NothingToRun_IsRefused()
	{
		SshSteps steps = new(new SshOptions(), logger: null, meterFactory: null);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Assert.Throws<ArgumentException>(() => { _ = steps.ExecuteCommandV1Async(new SshCommandRequestV1(" "), cancellationToken); });
		Assert.Throws<ArgumentException>(() => { _ = steps.ExecuteScriptV1Async(new SshScriptRequestV1([]), cancellationToken); });
		Assert.Throws<ArgumentException>(() => { _ = steps.ExecuteScriptV1Async(new SshScriptRequestV1(null!), cancellationToken); });
	}

	/// <summary>Verifies that a transfer needs a remote path and exactly one of a local path and inline content.</summary>
	/// <param name="remotePath">The remote path.</param>
	/// <param name="localPath">The local path.</param>
	/// <param name="inline">Whether inline content is supplied or asked for.</param>
	[Theory]
	[InlineData(" ", null, true)]
	[InlineData("remote.txt", null, false)]
	[InlineData("remote.txt", "/data/file.txt", true)]
	public void SftpStep_IncompleteRequest_IsRefused(string remotePath, string? localPath, bool inline)
	{
		SftpSteps steps = new(new SshOptions(), logger: null, meterFactory: null);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Assert.Throws<ArgumentException>(() => { _ = steps.UploadV1Async(new SftpUploadRequestV1(remotePath, localPath, inline ? "aGk=" : null), cancellationToken); });
		Assert.Throws<ArgumentException>(() => { _ = steps.DownloadV1Async(new SftpDownloadRequestV1(remotePath, localPath, inline), cancellationToken); });
	}

	private static Task RunAsync(string step, SshSteps ssh, SftpSteps sftp, string directory, CancellationToken cancellationToken)
	{
		string source = Path.Combine(directory, "upload.txt");

		return step switch
		{
			COMMAND => ssh.ExecuteCommandV1Async(new SshCommandRequestV1("uptime"), cancellationToken),
			SCRIPT => ssh.ExecuteScriptV1Async(new SshScriptRequestV1(["uptime"]), cancellationToken),
			PROBE => ssh.TestConnectionV1Async(new SshConnectivityRequestV1(), cancellationToken),
			INLINE_UPLOAD => sftp.UploadV1Async(new SftpUploadRequestV1("remote.txt", InlineContentBase64: "aGk="), cancellationToken),
			LOCAL_UPLOAD => sftp.UploadV1Async(new SftpUploadRequestV1("remote.txt", LocalPath: source), cancellationToken),
			INLINE_DOWNLOAD => sftp.DownloadV1Async(new SftpDownloadRequestV1("remote.txt", ReturnInlineContent: true), cancellationToken),
			LOCAL_DOWNLOAD => sftp.DownloadV1Async(new SftpDownloadRequestV1("remote.txt", LocalPath: Path.Combine(directory, "download.txt")), cancellationToken),
			_ => throw new ArgumentOutOfRangeException(nameof(step), step, message: null),
		};
	}

	private static SshOptions Options(int port)
		=> new() { Host = "127.0.0.1", Port = port, Username = "user", Password = "password", HostKeyVerification = SshHostKeyVerificationMode.AcceptAny };

	/// <summary>A loopback listener that closes every connection it accepts.</summary>
	private sealed class ClosingServer : IDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

		public ClosingServer()
		{
			_listener.Start();
			Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
			_ = CloseEveryConnectionAsync();
		}

		public int Port { get; }

		public void Dispose() => _listener.Dispose();

		private async Task CloseEveryConnectionAsync()
		{
			try
			{
				while (true)
				{
					using TcpClient client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
				}
			}
			catch (Exception exception) when (exception is SocketException or ObjectDisposedException or InvalidOperationException)
			{
				// The listener was disposed.
			}
		}
	}

	/// <summary>Records the measurements of the meters it creates.</summary>
	private sealed class RecordingMeterFactory : IMeterFactory
	{
		private readonly ConcurrentQueue<(string Name, double Value)> _measurements = new();
		private readonly List<Meter> _meters = [];
		private readonly MeterListener _listener = new();

		public RecordingMeterFactory()
		{
			_listener.InstrumentPublished = (instrument, listener) =>
			{
				if (ReferenceEquals(instrument.Meter.Scope, this))
				{
					listener.EnableMeasurementEvents(instrument);
				}
			};
			_listener.SetMeasurementEventCallback<long>((instrument, value, _, _) => _measurements.Enqueue((instrument.Name, value)));
			_listener.SetMeasurementEventCallback<double>((instrument, value, _, _) => _measurements.Enqueue((instrument.Name, value)));
			_listener.Start();
		}

		public Meter Create(MeterOptions options)
		{
			Meter meter = new(options.Name, options.Version, options.Tags, scope: this);
			_meters.Add(meter);
			return meter;
		}

		public double Total(string name) => _measurements.Where(measurement => measurement.Name == name).Sum(static measurement => measurement.Value);

		public int Count(string name) => _measurements.Count(measurement => measurement.Name == name);

		public void Dispose()
		{
			_listener.Dispose();
			foreach (Meter meter in _meters)
			{
				meter.Dispose();
			}
		}
	}

	/// <summary>Records the exceptions a step logs.</summary>
	/// <typeparam name="T">The category of the logger.</typeparam>
	private sealed class RecordingLogger<T> : ILogger<T>
	{
		public ConcurrentQueue<Exception> Exceptions { get; } = new();

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (exception is not null)
			{
				Exceptions.Enqueue(exception);
			}
		}
	}
}
