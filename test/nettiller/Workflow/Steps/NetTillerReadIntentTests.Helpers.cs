// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Text.RegularExpressions;

using GoldBull.NetTiller.Workflow.Steps.Internal;

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerReadIntentTests
{
	private async Task<DeviceCommandResultV2> RunOutcomeAsync(string outcome, DeviceCommandIntent intent, bool batch, bool raise)
	{
		DeviceCommandOptions options = (outcome == "error-pattern" ? DeviceCommandOptions.None : DeviceCommandOptions.ParseOutput) | (raise ? DeviceCommandOptions.OnErrorRaiseException : DeviceCommandOptions.None);
		string? errorPattern = outcome switch { "error-pattern" => "12:00", "bad-pattern" => "(", _ => null };
		NetTillerCommandSteps commands = CommandsFor(outcome);
		if (!batch)
		{
			return await commands.SendCommandV2Async(new DeviceCommandRequestV2("show clock") { Options = options, ErrorPattern = errorPattern, Intent = intent }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		DeviceCommandBatchResultV2 results = await commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock"]) { Options = options, ErrorPattern = errorPattern, Intent = intent }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		return Assert.Single(results.Results);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The providers that the rig builds are disposed with the test.")]
	private NetTillerCommandSteps CommandsFor(string outcome)
	{
		// A failure that the library words by the intent it is given: a real session over a scripted device.
		if (outcome is "no-reply" or "channel-closed" or "write-lost")
		{
			Rig rig = Build((transport, data) =>
			{
				if (data != "show clock\n")
				{
					return null;
				}

				if (outcome == "write-lost")
				{
					throw new DeviceConnectionException("The connection was lost.");
				}

				if (outcome == "channel-closed")
				{
					transport.Close();
					return [];
				}

				return [new ScriptChunk("show clock\r\n")];
			});
			return new NetTillerCommandSteps(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core), parser: null);
		}

		FakeNetTillerClient client = new();
		client.OnSendCommand = (_, command, sent) => outcome switch
		{
			"step-timeout" => NeverAnswersAsync(client, command),
			"step-abandoned" => new TaskCompletionSource<CommandResult>().Task,
			"library-unclassified" => throw new NetTillerException("Failed."),
			"library-unclassified-repeatable" => throw new NetTillerException("Failed.") { IsRetriable = true },
			"library-unclassified-untouched" => throw new NetTillerException("Failed.") { DeviceStateImpact = DeviceStateImpact.None },
			"library-connect-timeout" => throw new DeviceConnectTimeoutException("Too slow."),

			// What the library reports for these depends on the intent it is given: not retriable once a command that may change the device was sent.
			"prompt-lost" => throw (sent!.Intent == CommandIntent.ReadOnly ? new DevicePromptNotFoundException("No prompt.") : new DevicePromptNotFoundException("No prompt.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown }),
			"pattern-timeout" => throw new DeviceReadException("A pattern timed out.", new RegexMatchTimeoutException()) { IsRetriable = sent!.Intent == CommandIntent.ReadOnly },
			"auth" => throw new DeviceAuthenticationException("Refused."),
			"enable" => throw new DeviceModeException("Enable failed.") { Kind = DeviceModeKind.Enable },
			"mode" => throw new DeviceModeException("The mode was not entered.") { Kind = DeviceModeKind.Config },
			"host-key" => throw new DeviceHostKeyException("Not trusted."),
			"unsupported" => throw new DeviceUnsupportedException("Refused."),
			"output-limit" => throw new DeviceOutputLimitExceededException("Too much output."),
			"busy" => throw new DeviceBusyException("No slot."),
			"lease-store" => throw new DeviceLeaseStoreException("No lease."),
			_ => Task.FromResult(new CommandResult { Command = command, Output = "12:00:00 UTC" }),
		};
		ICliOutputParser? parser = outcome switch
		{
			"no-parser" => null,
			"no-template" => Answers(ParseStatus.TemplateNotFound),
			"parse-failed" => Answers(ParseStatus.Failed),
			"parse-status-unknown" => Answers((ParseStatus)99),
			"parser-throws" => new FakeCliOutputParser(static (_, _, _, _) => throw new InvalidOperationException("The parser failed.")),
			"parser-times-out" => new FakeCliOutputParser(static (_, _, _, _) => throw new TimeoutException("The parser gave up.")),
			"parser-cancels" => new FakeCliOutputParser(static (_, _, _, _) => throw new OperationCanceledException("The parser stopped.")),
			_ => Answers(ParseStatus.Empty),
		};
		NetTillerStepExecutor executor = outcome is "step-timeout" or "step-abandoned" ? ShortLimitExecutor() : TestHarness.Executor();
		return new NetTillerCommandSteps(client, new ClientDeviceRunner(client), executor, parser);

		static FakeCliOutputParser Answers(ParseStatus status) => new((_, _, _, _) => new ParseOutcome(status, [], status == ParseStatus.Empty ? null : "The parser said no."));
	}

	private static async Task<CommandResult> NeverAnswersAsync(FakeNetTillerClient client, string command)
	{
		await Task.Delay(Timeout.InfiniteTimeSpan, client.LastCommandToken).ConfigureAwait(false);
		return new CommandResult { Command = command, Output = string.Empty };
	}

	// A step limit and a grace for a body that does not let go that are both short.
	private static NetTillerStepExecutor ShortLimitExecutor() => TestHarness.Executor(
		TestHarness.StepOptions(static o => o.StepTimeout = TimeSpan.FromMilliseconds(100)),
		TestHarness.CoreOptions(static o => o.SessionCloseTimeout = TimeSpan.FromMilliseconds(100)));

	private Rig Build(Func<ScriptedDeviceTransport, string, IReadOnlyList<ScriptChunk>?> intercept, Action<IServiceCollection>? register = null)
	{
		NetTillerOptions core = TestHarness.CoreOptions(
			static options =>
			{
				options.PrivilegedModeSecret = null;
				options.MaxConcurrentSessionsPerDevice = 1;
				options.SessionAcquireTimeout = TimeSpan.Zero;
			});
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		InterceptingFactory transports = new(_time, device, intercept);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IOptions<NetTillerOptions>>(Options.Create(core));
		register?.Invoke(services);
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), transports);
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return new Rig(core, provider.GetRequiredService<INetTillerClient>(), transports);
	}

	private sealed record Rig(NetTillerOptions Core, INetTillerClient Client, InterceptingFactory Transports)
	{
		public IEnumerable<string> Written => Transports.Transports.SelectMany(static transport => transport.Writes);
	}

	// A transcript that cannot keep the text that holds the marker.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The recorder of the session owns and disposes the transcript it opens.")]
	private sealed class FailingTranscriptSink(string marker) : ISessionTranscriptSink
	{
		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
			=> ValueTask.FromResult<ISessionTranscript>(new Transcript(marker));

		private sealed class Transcript(string marker) : ISessionTranscript
		{
			public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
				=> entry.Text?.Contains(marker, StringComparison.Ordinal) == true ? throw new IOException("The disk is full.") : ValueTask.CompletedTask;

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}

	private sealed class CapturingRunner(IDeviceRunner inner) : IDeviceRunner
	{
		public NetTillerException? Failure { get; private set; }

		public async Task<T> RunAsync<T>(DeviceTarget target, Func<IDeviceOperations, CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
		{
			try
			{
				return await inner.RunAsync(target, operation, cancellationToken).ConfigureAwait(false);
			}
			catch (NetTillerException failure)
			{
				Failure = failure;
				throw;
			}
		}
	}

	private sealed class InterceptingFactory(ManualTimeProvider time, CiscoIosScript device, Func<ScriptedDeviceTransport, string, IReadOnlyList<ScriptChunk>?> intercept) : IDeviceTransportFactory
	{
		public List<ScriptedDeviceTransport> Transports { get; } = [];

		public string Name => TestProtocols.SSH;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			ScriptedDeviceTransport transport = device.Attach(time);
			Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
			transport.Responder = data => intercept(transport, data) ?? inner(data);
			Transports.Add(transport);
			return ValueTask.FromResult<IDeviceTransport>(transport);
		}
	}
}
