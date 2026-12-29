// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Automation;

/// <summary>
/// Runs scripts that wait for prompts on a channel and answer them.
/// </summary>
/// <remarks>
/// <para>
/// It works on the text of the output with control functions removed and does not emulate a screen. It reads the channel
/// while a script runs, and keeps what one script did not match for the next one.
/// </para>
/// <para>
/// Specification: Ecma-48 (5th edition) section 5.4, at
/// <see href="https://ecma-international.org/publications-and-standards/standards/ecma-48/"/>.
/// </para>
/// </remarks>
public sealed class SshAutomation
{
	// How many times the buffer limit may be waiting already when something is to be sent.
	private const int DRAIN_FACTOR = 16;

	private readonly ISshChannel _channel;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;
	private readonly TimeSpan _timeout;
	private readonly TimeSpan _matchTimeout;
	private readonly int _limit;
	private readonly SshTerminalEncoding _encoding;
	private readonly HashSet<string> _secrets = new(StringComparer.Ordinal);
	private Output[]? _outputs;
	private int _running;

	/// <summary>Creates the automation of a channel.</summary>
	/// <param name="channel">The channel of a shell or command, which the caller owns.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <param name="timeProvider">The clock of the time limits, or <see langword="null"/> for the system's.</param>
	/// <param name="logger">The log, which gets no secret answer, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="channel"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit is not positive and finite.</exception>
	public SshAutomation(ISshChannel channel, SshAutomationOptions? options = null, TimeProvider? timeProvider = null, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(channel);
		options ??= new SshAutomationOptions();
		CheckTime(options.Timeout, nameof(options));
		CheckTime(options.MatchTimeout, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.BufferLimit, nameof(options));

		_channel = channel;
		_time = timeProvider ?? TimeProvider.System;
		_logger = logger;
		_timeout = options.Timeout;
		_matchTimeout = options.MatchTimeout;
		_limit = options.BufferLimit;
		_encoding = options.Encoding;
	}

	/// <summary>Runs the steps of a script in their order.</summary>
	/// <param name="steps">The steps.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Nothing is sent once it is
	/// cancelled.
	/// </param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the script saw.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when a step waits for both a text and a pattern or for an empty one, or its pattern is not valid.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a time limit of a step is not positive and finite.</exception>
	/// <exception cref="InvalidOperationException">Thrown when another script of this instance is running.</exception>
	/// <exception cref="SshAutomationException">Thrown when a step fails.</exception>
	public Task<SshAutomationResult> RunAsync(IReadOnlyList<SshAutomationStep> steps, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(steps);

		// Everything that can be wrong with a script is found before any of it runs.
		Expectation?[] expected = [.. steps.Select(Expect)];
		SshAutomationStep[] script = [.. steps];

		return Interlocked.CompareExchange(ref _running, 1, 0) == 0
			? RunScriptAsync(script, expected, cancellationToken)
			: throw new InvalidOperationException("Another script of this instance is running.");
	}

	private static void CheckTime(TimeSpan time, string name)
	{
		if (time <= TimeSpan.Zero || time.TotalMilliseconds >= int.MaxValue)
		{
			throw new ArgumentOutOfRangeException(name, "A time limit is positive and finite.");
		}
	}

	private Expectation? Expect(SshAutomationStep step)
	{
		ArgumentNullException.ThrowIfNull(step, nameof(step));

		if (step.Timeout is { } time)
		{
			CheckTime(time, nameof(step));
		}

		if (step.ExpectText is { } text)
		{
			return step.ExpectPattern is null && text.Length > 0
				? new Expectation(step.Source, text, pattern: null)
				: throw new ArgumentException("A step waits for one text or pattern, which is not empty.", nameof(step));
		}

		return step.ExpectPattern is { } pattern
			? pattern.Length > 0
				? new Expectation(step.Source, text: null, new Regex(pattern, RegexOptions.CultureInvariant, _matchTimeout))
				: throw new ArgumentException("A step waits for one text or pattern, which is not empty.", nameof(step))
			: null;
	}

	private async Task<SshAutomationResult> RunScriptAsync(SshAutomationStep[] steps, Expectation?[] expected, CancellationToken cancellationToken)
	{
		using CancellationTokenSource reading = new();
		Script script = new(new SshAutomationTranscript(_limit, _secrets), reading.Token, cancellationToken);
		List<string> matches = [];

		try
		{
			_outputs ??=
			[
				new Output(_channel.Stream, new SshTerminalParser(_encoding), Decoder()),
				new Output(_channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR), new SshTerminalParser(_encoding), Decoder()),
			];

			for (int i = 0; i < steps.Length; i++)
			{
				cancellationToken.ThrowIfCancellationRequested();
				script.Index = i;
				SshAutomationStep step = steps[i];
				using CancellationTokenSource deadline = new(step.Timeout ?? _timeout, _time);
				using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);

				if (expected[i] is { } wanted)
				{
					matches.Add(await WaitAsync(script, wanted, limit.Token).ConfigureAwait(false));
				}

				if (step.Send is { } send)
				{
					await SendAsync(script, send, step.Secret, limit.Token).ConfigureAwait(false);

					if (step.Secret)
					{
						script.Answered = expected[i];
					}
				}
			}

			return new SshAutomationResult { Matches = [.. matches.Select(Masked)], Transcript = script.Transcript.ToString() };
		}
		finally
		{
			await StopReadingAsync(script, reading).ConfigureAwait(false);
			Volatile.Write(ref _running, 0);
		}
	}

	private Decoder Decoder() => (_encoding == SshTerminalEncoding.EightBit ? Encoding.Latin1 : Encoding.UTF8).GetDecoder();

	private string Masked(string match) =>
		_secrets.Aggregate(match, static (text, secret) => text.Replace(secret, SshAutomationTranscript.MASK, StringComparison.Ordinal));

	// The exception holds neither output nor anything sent in its message, and has no cause that might.
	private SshAutomationException Fail(Script script, SshAutomationFailure failure, string message)
	{
		SshAutomationLog.Failed(_logger, script.Index, failure);

		return new SshAutomationException(string.Create(CultureInfo.InvariantCulture, $"Step {script.Index} failed: {message}"))
		{
			Failure = failure,
			StepIndex = script.Index,
			Transcript = script.Transcript.ToString(),
		};
	}

	// The end of a wait whose token was cancelled: by the caller, or else by the time limit.
	private void CheckLimit(Script script, CancellationToken limit)
	{
		script.Cancellation.ThrowIfCancellationRequested();

		if (limit.IsCancellationRequested)
		{
			throw Fail(script, SshAutomationFailure.Timeout, "the time limit passed.");
		}
	}

	private async Task<string> WaitAsync(Script script, Expectation wanted, CancellationToken limit)
	{
		Output output = _outputs![(int)wanted.Source];
		Task over = Task.Delay(Timeout.Infinite, limit);

		while (true)
		{
			(int Start, int Length)? found = Find(script, wanted, output.Unmatched);
			CheckRepeated(script, wanted, found?.Start);

			if (found is (int start, int length))
			{
				string match = output.Unmatched.Substring(start, length);
				output.Unmatched = output.Unmatched[(start + length)..];
				script.Answered = null;

				return match;
			}

			if ((_encoding == SshTerminalEncoding.EightBit ? output.Unmatched.Length : Encoding.UTF8.GetByteCount(output.Unmatched)) > _limit)
			{
				throw Fail(script, SshAutomationFailure.BufferLimit, "more output arrived than the buffer holds.");
			}

			if (output.Ended)
			{
				throw Fail(script, SshAutomationFailure.ChannelClosed, "the channel closed.");
			}

			CheckLimit(script, limit);
			StartReading(script);
			_ = await Task.WhenAny(_outputs.Where(static item => item.Read is not null).Select(static item => (Task)item.Read!).Append(over)).ConfigureAwait(false);
			_ = TakeRead(script);

			// What no step waits on is kept too, up to the limit, so that it does not hold the channel back.
			foreach (Output other in _outputs)
			{
				if (other != output)
				{
					Trim(other);
				}
			}
		}
	}

	private (int Start, int Length)? Find(Script script, Expectation wanted, string text)
	{
		if (wanted.Text is { } expected)
		{
			int at = text.IndexOf(expected, StringComparison.Ordinal);

			return at < 0 ? null : (at, expected.Length);
		}

		try
		{
			Match match = wanted.Pattern!.Match(text);

			return match.Success ? (match.Index, match.Length) : null;
		}
		catch (RegexMatchTimeoutException)
		{
			// Without the cause, which holds the output.
			throw Fail(script, SshAutomationFailure.MatchTimeout, "a pattern took longer than its limit.");
		}
	}

	// The prompt a secret answered must not show again before the next step's text does.
	private void CheckRepeated(Script script, Expectation? wanted, int? found)
	{
		if (script.Answered is not { } answered)
		{
			return;
		}

		if (Find(script, answered, _outputs![(int)answered.Source].Unmatched) is (int at, _)
			&& (found is null || wanted!.Source != answered.Source || at < found))
		{
			throw Fail(script, SshAutomationFailure.RepeatedPrompt, "a prompt that a secret answered was shown again.");
		}
	}

	private void Trim(Output output)
	{
		if (output.Unmatched.Length > _limit)
		{
			output.Unmatched = output.Unmatched[^_limit..];
		}
	}

	private async Task SendAsync(Script script, string send, bool secret, CancellationToken limit)
	{
		// What has arrived by now was not sent in answer to this, so no later step matches it.
		StartReading(script);

		for (long drained = 0; _outputs!.Any(static output => output.Read is { IsCompleted: true });)
		{
			drained += TakeRead(script);
			CheckRepeated(script, wanted: null, found: null);
			Array.ForEach(_outputs!, Trim);
			CheckLimit(script, limit);

			if (drained > (long)DRAIN_FACTOR * _limit)
			{
				throw Fail(script, SshAutomationFailure.BufferLimit, "output arrives faster than it can be read.");
			}

			StartReading(script);
		}

		foreach (Output output in _outputs!)
		{
			output.Unmatched = string.Empty;
		}

		CheckLimit(script, limit);
		string shown = secret ? SshAutomationTranscript.MASK : send;

		if (secret && send.TrimEnd('\r', '\n') is { Length: > 0 } kept)
		{
			_secrets.Add(kept);
		}

		script.Transcript.Add(shown);
		SshAutomationLog.Sending(_logger, script.Index, secret);

		try
		{
			await _channel.Stream.WriteAsync(Encoding.UTF8.GetBytes(send), limit).ConfigureAwait(false);
			await _channel.Stream.FlushAsync(limit).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			CheckLimit(script, limit);

			throw Fail(script, SshAutomationFailure.ChannelClosed, "the channel closed.");
		}
		catch (Exception exception) when (exception is IOException or SshException or ObjectDisposedException or InvalidOperationException)
		{
			throw Fail(script, SshAutomationFailure.ChannelClosed, "the channel closed.");
		}
	}

	private void StartReading(Script script)
	{
		foreach (Output output in _outputs!)
		{
			if (!output.Ended)
			{
				output.Read ??= output.Stream.ReadAsync(output.Buffer, script.Reading).AsTask();
			}
		}
	}

	// Takes what the reads that are done brought, and returns how many bytes that was.
	private int TakeRead(Script script)
	{
		int taken = 0;

		foreach (Output output in _outputs!)
		{
			if (output.Read is not { IsCompleted: true } read)
			{
				continue;
			}

			output.Read = null;

			if (read.IsCanceled)
			{
				continue;
			}

			// A stream that fails has ended; the failure may hold text of the peer and is not passed on.
			int count = read.Exception is null ? read.Result : 0;
			output.Ended = count == 0;
			taken += count;
			Receive(script, output, output.Buffer.AsSpan(0, count));
		}

		return taken;
	}

	private static void Receive(Script script, Output output, ReadOnlySpan<byte> data)
	{
		if (data.IsEmpty)
		{
			return;
		}

		char[] characters = new char[output.Decoder.GetCharCount(data, flush: false)];
		string received = new(characters, 0, output.Decoder.GetChars(data, characters, flush: false));
		StringBuilder plain = new();

		foreach (SshTerminalToken token in output.Parser.Parse(data))
		{
			if (token.Kind == SshTerminalTokenKind.Text)
			{
				plain.Append(token.Text);
			}
		}

		string text = plain.ToString();
		output.Unmatched += text;
		script.Transcript.Watch(output.Stream, received);
		script.Transcript.Watch(output.Parser, text);
		script.Transcript.Add(received);
	}

	// No read stays behind a script; what one brought at the last moment is kept for the next.
	private async Task StopReadingAsync(Script script, CancellationTokenSource reading)
	{
		await reading.CancelAsync().ConfigureAwait(false);

		if (_outputs is null)
		{
			return;
		}

		foreach (Output output in _outputs)
		{
			if (output.Read is { } read)
			{
				await ((Task)read).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}
		}

		_ = TakeRead(script);
		Array.ForEach(_outputs, Trim);
	}

	private sealed class Expectation(SshAutomationSource source, string? text, Regex? pattern)
	{
		public SshAutomationSource Source => source;

		public string? Text => text;

		public Regex? Pattern => pattern;
	}

	// One stream of the channel and what of it no step has matched.
	private sealed class Output(Stream stream, SshTerminalParser parser, Decoder decoder)
	{
		public Stream Stream => stream;

		public SshTerminalParser Parser => parser;

		public Decoder Decoder => decoder;

		public byte[] Buffer { get; } = new byte[4096];

		public Task<int>? Read { get; set; }

		public bool Ended { get; set; }

		public string Unmatched { get; set; } = string.Empty;
	}

	private sealed class Script(SshAutomationTranscript transcript, CancellationToken reading, CancellationToken cancellation)
	{
		public SshAutomationTranscript Transcript => transcript;

		public CancellationToken Reading => reading;

		public CancellationToken Cancellation => cancellation;

		public int Index { get; set; }

		/// <summary>Gets or sets what the last secret answered, until a later wait succeeds.</summary>
		public Expectation? Answered { get; set; }
	}
}
