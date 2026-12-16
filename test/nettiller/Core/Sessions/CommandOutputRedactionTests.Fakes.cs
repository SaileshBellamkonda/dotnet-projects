// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class CommandOutputRedactionTests
{
	private sealed class ThrowingScan : IStatefulSecretLineScan
	{
		public void Observe(string line, int indent) => throw new InvalidOperationException("plugin failure");

		public string Redact(string line, int indent) => throw new InvalidOperationException("plugin failure");
	}

	private sealed class QuotingFailureParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			new(ParseStatus.Failed, [], "cannot parse: " + rawOutput);
	}

	private sealed class VaultScan : IStatefulSecretLineScan
	{
		private bool _inVault;

		public void Observe(string line, int indent)
		{
			if (indent == 0)
			{
				_inVault = line == "section vault";
			}
		}

		public string Redact(string line, int indent) =>
			_inVault && indent > 0 && line.AsSpan(indent).StartsWith("entry ", StringComparison.Ordinal) && !line.EndsWith(ConfigRedactor.MASK, StringComparison.Ordinal)
				? line[..(indent + 6)] + ConfigRedactor.MASK
				: line;
	}

	private sealed class CapturingParser : ICliOutputParser
	{
		public string? Seen { get; private set; }

		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			Seen = rawOutput;
			return new ParseOutcome(ParseStatus.Parsed, [new ParsedRecord(new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>())]);
		}
	}

	private sealed class CapturingSessionFactory(IDeviceSessionFactory inner) : IDeviceSessionFactory
	{
		public DeviceConnectionOptions? Seen { get; private set; }

		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			Seen = options;
			return inner.ConnectAsync(options, cancellationToken);
		}
	}

	// A factory that makes its own options for the session it opens and so drops whatever the client put on the options it was given.
	private sealed class RebuildingSessionFactory(IDeviceSessionFactory inner, ManualTimeProvider time, TextWriter? transcriptWriter = null) : IDeviceSessionFactory
	{
		public DeviceSession? Last { get; private set; }

		public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			Last = await inner.ConnectAsync(TestSessions.Options("cisco_ios", time, transcriptWriter: transcriptWriter), cancellationToken);
			return Last;
		}
	}

	private sealed class SilentSink : ISessionTranscriptSink
	{
		private int _opened;

		public int Opened => Volatile.Read(ref _opened);

		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _opened);
			return ValueTask.FromException<ISessionTranscript>(new NotSupportedException());
		}
	}
}
