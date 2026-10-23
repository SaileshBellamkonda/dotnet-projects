// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// An in-memory <see cref="IDeviceTransport"/> that plays a scripted device: it answers writes with canned output,
/// echoes commands, changes prompts, delays output, and can disconnect, all on a <see cref="ManualTimeProvider"/>.
/// </summary>
/// <remarks>
/// <para>
/// Responses are chosen for each write in this order: exact-write rules and regular expression rules in registration
/// order, then the optional <see cref="Responder"/> (a device simulator), then the default behaviour, which echoes the
/// write (line feeds become <c>\r\n</c>) and prints <see cref="Prompt"/>.
/// </para>
/// <para>
/// <see cref="WaitForDataAsync"/> never sleeps: when nothing is readable it advances the fake clock to the next scheduled
/// output (or by the whole timeout when there is none). It returns <see langword="true"/> only when data is readable,
/// so a wait loop that cannot end trips the fuse after six fake hours instead of hanging the test.
/// </para>
/// </remarks>
public sealed class ScriptedDeviceTransport : IDeviceTransport
{
	private static readonly TimeSpan _fuse = TimeSpan.FromHours(6);

	private readonly ManualTimeProvider _time;

	private readonly TimeSpan _fuseDeadline;

	private readonly List<(TimeSpan Due, long Sequence, string Text)> _pending = [];

	private readonly List<string> _writes = [];

	private readonly List<Rule> _rules = [];

	private long _sequence;

	private bool _remoteClosed;

	/// <summary>Initializes a new instance of the <see cref="ScriptedDeviceTransport"/> class.</summary>
	/// <param name="time">The fake clock the transport advances while waiting.</param>
	/// <param name="prompt">The initial prompt printed by the default behaviour.</param>
	public ScriptedDeviceTransport(ManualTimeProvider time, string prompt = "router#")
	{
		ArgumentNullException.ThrowIfNull(time);

		_time = time;
		_fuseDeadline = time.Elapsed + _fuse;
		Prompt = prompt;
	}

	/// <summary>Gets or sets the prompt printed at the end of default responses.</summary>
	public string Prompt { get; set; }

	/// <summary>Gets or sets a device simulator consulted when no rule matched; return <see langword="null"/> to fall back to the default behaviour.</summary>
	public Func<string, IReadOnlyList<ScriptChunk>?>? Responder { get; set; }

	/// <summary>Gets every string written to the device, in order.</summary>
	public IReadOnlyList<string> Writes => _writes;

	/// <summary>Gets whether the session disposed the transport.</summary>
	public bool Disposed { get; private set; }

	/// <inheritdoc/>
	public bool IsAlive => !_remoteClosed && !Disposed;

	/// <summary>Makes text readable now.</summary>
	/// <param name="text">The raw text.</param>
	/// <returns>This transport.</returns>
	public ScriptedDeviceTransport Emit(string text) => EmitAfter(TimeSpan.Zero, text);

	/// <summary>Makes text readable after a delay of fake time.</summary>
	/// <param name="delay">The delay.</param>
	/// <param name="text">The raw text.</param>
	/// <returns>This transport.</returns>
	public ScriptedDeviceTransport EmitAfter(TimeSpan delay, string text)
	{
		_pending.Add((_time.Elapsed + delay, _sequence++, text));
		return this;
	}

	/// <summary>Answers an exact write with raw text (no automatic echo or prompt).</summary>
	/// <param name="write">The exact text the session writes, for example <c>"show version\n"</c>.</param>
	/// <param name="response">The raw text to send.</param>
	/// <returns>This transport.</returns>
	public ScriptedDeviceTransport On(string write, string response) =>
		On(write, [new ScriptChunk(response)]);

	/// <summary>Answers an exact write with chunks of raw text that may be delayed.</summary>
	/// <param name="write">The exact text the session writes.</param>
	/// <param name="chunks">The response pieces.</param>
	/// <returns>This transport.</returns>
	public ScriptedDeviceTransport On(string write, IReadOnlyList<ScriptChunk> chunks)
	{
		_rules.Add(new Rule(candidate => string.Equals(candidate, write, StringComparison.Ordinal), _ => chunks));
		return this;
	}

	/// <summary>Answers writes that match a regular expression.</summary>
	/// <param name="pattern">The regular expression tested against each write.</param>
	/// <param name="respond">Builds the response chunks from the match.</param>
	/// <returns>This transport.</returns>
	public ScriptedDeviceTransport OnRegex(string pattern, Func<Match, IReadOnlyList<ScriptChunk>> respond)
	{
		Regex regex = new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
		_rules.Add(new Rule(regex.IsMatch, candidate => respond(regex.Match(candidate))));
		return this;
	}

	/// <summary>Answers a command like a device: echo, output lines, then the prompt.</summary>
	/// <param name="command">The command without its line ending; both <c>\n</c> and <c>\r\n</c> endings match.</param>
	/// <param name="outputLines">The output lines (each is terminated with <c>\r\n</c>).</param>
	/// <returns>This transport.</returns>
	public ScriptedDeviceTransport Command(string command, params IEnumerable<string> outputLines)
	{
		_rules.Add(new Rule(
			candidate => string.Equals(candidate.TrimEnd('\r', '\n'), command, StringComparison.Ordinal),
			_ => [new ScriptChunk(command + "\r\n" + string.Concat(outputLines.Select(static line => line + "\r\n")) + Prompt)]));
		return this;
	}

	/// <summary>Disconnects the device: the channel closes but data already scheduled stays readable.</summary>
	public void Close() => _remoteClosed = true;

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);
		cancellationToken.ThrowIfCancellationRequested();
		ObjectDisposedException.ThrowIf(Disposed, this);
		if (_remoteClosed)
		{
			throw new IOException("The scripted device closed the channel.");
		}

		_writes.Add(data);

		foreach (Rule rule in _rules)
		{
			if (rule.Matches(data))
			{
				Schedule(rule.Respond(data));
				return ValueTask.CompletedTask;
			}
		}

		IReadOnlyList<ScriptChunk>? simulated = Responder?.Invoke(data);
		if (simulated is not null)
		{
			Schedule(simulated);
			return ValueTask.CompletedTask;
		}

		// Default behaviour: echo the write, then print the prompt.
		Emit(data.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal) + Prompt);
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		TimeSpan now = _time.Elapsed;
		List<(TimeSpan Due, long Sequence, string Text)> ready = [.. _pending.Where(item => item.Due <= now).OrderBy(item => item.Due).ThenBy(item => item.Sequence)];
		if (ready.Count == 0)
		{
			return string.Empty;
		}

		_pending.RemoveAll(item => item.Due <= now);
		return string.Concat(ready.Select(static item => item.Text));
	}

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (_pending.Any(item => item.Due <= _time.Elapsed))
		{
			return ValueTask.FromResult(true);
		}

		if (!IsAlive)
		{
			return ValueTask.FromResult(false);
		}

		TimeSpan wait = timeout < TimeSpan.Zero ? TimeSpan.FromHours(1) : timeout;
		if (_pending.Count > 0)
		{
			TimeSpan untilNext = _pending.Min(item => item.Due) - _time.Elapsed;
			if (untilNext <= wait)
			{
				Advance(untilNext);
				return ValueTask.FromResult(true);
			}
		}

		Advance(wait);
		return ValueTask.FromResult(false);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		Disposed = true;
		return ValueTask.CompletedTask;
	}

	private void Schedule(IReadOnlyList<ScriptChunk> chunks)
	{
		foreach (ScriptChunk chunk in chunks)
		{
			EmitAfter(chunk.Delay, chunk.Text);
		}
	}

	private void Advance(TimeSpan by)
	{
		_time.Advance(by);
		if (_time.Elapsed > _fuseDeadline)
		{
			throw new InvalidOperationException("Fake time ran past the fuse limit: a wait loop in the code under test is not terminating.");
		}
	}

	private sealed record Rule(Func<string, bool> Matches, Func<string, IReadOnlyList<ScriptChunk>> Respond);
}
