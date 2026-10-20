// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Security.Cryptography;

using GoldBull.DTFx.Activities.Ssh.Internal;

using Renci.SshNet.Common;
using Renci.SshNet.Security;

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Tests of <see cref="SshOperationRunner"/> over a client that connects nowhere: the order of a run, how each failure is mapped and what the instruments record.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshOperationRunnerTests
{
	/// <summary>
	/// Verifies that a successful run connects with the configured keepalive, runs the operation, detaches the host key handler and disposes the client.
	/// </summary>
	[Fact]
	public async Task RunAsync_Success_ConnectsRunsAndDisposes()
	{
		// Arrange
		using Run run = new();

		// Act
		string result = await run.RunAsync((_, _) =>
		{
			run.Client.Events.Add("operation");
			return Task.FromResult("done");
		});

		// Assert
		Assert.Equal("done", result);
		Assert.Equal(["subscribe", "connect", "operation", "unsubscribe", "dispose"], run.Client.Events);
		Assert.Equal(run.Options.KeepAliveInterval, run.Client.KeepAliveInterval);
		Assert.Equal(["active", "runs", "active", "duration"], run.Measurements.Select(static measurement => measurement.Instrument));
		Assert.Equal(0, run.Sum("active"));
	}

	/// <summary>
	/// Verifies that a failure of the operation is counted and thrown as a task failure with the message and the cause.
	/// </summary>
	[Fact]
	public async Task RunAsync_OperationFails_ThrowsATaskFailureAndCountsIt()
	{
		// Arrange
		using Run run = new();
		InvalidDataException cause = new("broken");

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => run.RunAsync((_, _) => Task.FromException<string>(cause)));

		// Assert
		Assert.Equal("broken", thrown.Message);
		Assert.Same(cause, thrown.InnerException);
		Assert.Equal(1, run.Sum("failures"));
		Assert.Equal(0, run.Sum("active"));
		Assert.Equal("dispose", run.Client.Events[^1]);
	}

	/// <summary>
	/// Verifies that a task failure of the operation is thrown as it is, even when the run has a connection failure mapper.
	/// </summary>
	[Fact]
	public async Task RunAsync_OperationThrowsATaskFailure_ThrowsItUnchangedAndSkipsTheMapper()
	{
		// Arrange
		using Run run = new();
		DurableTaskFailureException failure = new("exit status 1");

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => run.RunAsync((_, _) => Task.FromException<string>(failure), static _ => "mapped"));

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(1, run.Sum("failures"));
	}

	/// <summary>
	/// Verifies that a connection failure goes to the mapper, when one is given, instead of being thrown.
	/// </summary>
	[Fact]
	public async Task RunAsync_ConnectFailsWithAMapper_ReturnsTheMappedResult()
	{
		// Arrange
		using Run run = new();
		run.Client.ConnectFailure = new SshConnectionException("refused");

		// Act
		string result = await run.RunAsync(static (_, _) => Task.FromResult("not reached"), static ex => ex.Message);

		// Assert
		Assert.Equal("refused", result);
		Assert.Equal(1, run.Sum("failures"));
	}

	/// <summary>
	/// Verifies that a rejected host key, which the client reports only as a connection failure, is thrown with the reason of the rejection.
	/// </summary>
	[Fact]
	public async Task RunAsync_HostKeyRejected_ThrowsTheReasonOfTheRejection()
	{
		// Arrange
		using Run run = new();
		run.Options.HostKeyVerification = SshHostKeyVerificationMode.Strict;
		run.Options.HostKeyFingerprints["ssh.example.test"] = "SHA256:not-the-key-of-the-server";
		using RSA rsa = RSA.Create(2048);
		using RsaKey rsaKey = new(rsa.ExportRSAPrivateKey());
		run.Client.PresentedHostKey = new HostKeyEventArgs(new KeyHostAlgorithm("ssh-rsa", rsaKey));
		run.Client.ConnectFailure = new SshConnectionException("Key exchange negotiation failed.");

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => run.RunAsync(static (_, _) => Task.FromResult("not reached")));

		// Assert
		Assert.StartsWith("SSH host key verification failed for 'ssh.example.test'", thrown.Message, StringComparison.Ordinal);
		Assert.Same(run.Client.ConnectFailure, thrown.InnerException);
		Assert.Equal(1, run.Sum("failures"));
	}

	/// <summary>
	/// Verifies that a command that times out fails with the host and the timeout, and that the command line, which SSH.NET puts in
	/// the message of its exception, reaches neither the failure, its causes nor the log.
	/// </summary>
	[Theory]
	[InlineData(null, "Command on host 'ssh.example.test' timed out after 00:00:02.")]
	[InlineData(2, "Script execution failed on host 'ssh.example.test': command 2 timed out after 00:00:02.")]
	public async Task RunAsync_CommandTimesOut_NeverRepeatsTheCommandLine(int? commandNumber, string expected)
	{
		// Arrange
		const string COMMAND = "curl -H 'Authorization: Bearer sk-LEAK-7f3a' https://internal.example.test";
		using Run run = new();
		SshOperationTimeoutException timeout = new($"Command '{COMMAND}' timed out. (CommandTimeout: 00:00:02).");

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => run.RunAsync(async (_, _) =>
		{
			await SshOperationRunner.AwaitCommandAsync(Task.FromException(timeout), "ssh.example.test", TimeSpan.FromSeconds(2), commandNumber).ConfigureAwait(false);
			return "not reached";
		}));

		// Assert
		Assert.Equal(expected, thrown.Message);
		TimeoutException cause = Assert.IsType<TimeoutException>(thrown.InnerException);
		Assert.Equal(expected, cause.Message);
		Assert.Null(cause.InnerException);
		Assert.DoesNotContain("sk-LEAK", thrown.ToString(), StringComparison.Ordinal);
		CapturingLogger<SshOperationRunnerTests>.LogEntry entry = Assert.Single(run.Logger.Entries);
		Assert.DoesNotContain("sk-LEAK", $"{entry.Message}{entry.Exception}", StringComparison.Ordinal);
		Assert.Equal(1, run.Sum("failures"));
	}

	private sealed class Run : IDisposable
	{
		private readonly Meter _meter = new("ssh-runner-test-" + Guid.NewGuid().ToString("N"));
		private readonly MeterListener _listener = new();
		private readonly Counter<long> _runs;
		private readonly Counter<long> _failures;
		private readonly UpDownCounter<long> _active;
		private readonly Histogram<double> _duration;

		public Run()
		{
			_listener.InstrumentPublished = (instrument, listener) =>
			{
				if (ReferenceEquals(instrument.Meter, _meter))
				{
					listener.EnableMeasurementEvents(instrument);
				}
			};
			_listener.SetMeasurementEventCallback<long>((instrument, value, _, _) => Measurements.Add((instrument.Name, value)));
			_listener.SetMeasurementEventCallback<double>((instrument, value, _, _) => Measurements.Add((instrument.Name, value)));
			_listener.Start();
			_runs = _meter.CreateCounter<long>("runs");
			_failures = _meter.CreateCounter<long>("failures");
			_active = _meter.CreateUpDownCounter<long>("active");
			_duration = _meter.CreateHistogram<double>("duration");
		}

		public SshOptions Options { get; } = new() { Host = "ssh.example.test", Username = "user", Password = "secret", HostKeyVerification = SshHostKeyVerificationMode.AcceptAny };

		public FakeClient Client { get; } = new();

		public CapturingLogger<SshOperationRunnerTests> Logger { get; } = new();

		public List<(string Instrument, double Value)> Measurements { get; } = [];

		public double Sum(string instrument) => Measurements.Where(measurement => measurement.Instrument == instrument).Sum(static measurement => measurement.Value);

		public Task<string> RunAsync(Func<IBaseClient, SshConnectionContext, Task<string>> operation, Func<Exception, string>? onConnectionFailure = null)
			=> SshOperationRunner.RunAsync<IBaseClient, string>(Options, null, Logger, _ => Client, operation, _runs, _failures, _active, _duration, onConnectionFailure);

		public void Dispose()
		{
			_listener.Dispose();
			_meter.Dispose();
		}
	}

	private sealed class FakeClient : IBaseClient
	{
		public List<string> Events { get; } = [];

		public Exception? ConnectFailure { get; set; }

		public HostKeyEventArgs? PresentedHostKey { get; set; }

		public TimeSpan KeepAliveInterval { get; set; }

		public ConnectionInfo ConnectionInfo => throw new NotSupportedException();

		public bool IsConnected => true;

		private EventHandler<HostKeyEventArgs>? _hostKeyReceived;

		public event EventHandler<HostKeyEventArgs>? HostKeyReceived
		{
			add
			{
				Events.Add("subscribe");
				_hostKeyReceived += value;
			}
			remove
			{
				Events.Add("unsubscribe");
				_hostKeyReceived -= value;
			}
		}

		public event EventHandler<ExceptionEventArgs>? ErrorOccurred
		{
			add { }
			remove { }
		}

		public event EventHandler<SshIdentificationEventArgs>? ServerIdentificationReceived
		{
			add { }
			remove { }
		}

		public void Connect() => throw new NotSupportedException();

		public Task ConnectAsync(CancellationToken cancellationToken)
		{
			Events.Add("connect");
			if (PresentedHostKey is not null)
			{
				_hostKeyReceived?.Invoke(this, PresentedHostKey);
			}

			return ConnectFailure is null ? Task.CompletedTask : Task.FromException(ConnectFailure);
		}

		public void Disconnect() => throw new NotSupportedException();

		public void SendKeepAlive() => throw new NotSupportedException();

		public void Dispose() => Events.Add("dispose");
	}
}
