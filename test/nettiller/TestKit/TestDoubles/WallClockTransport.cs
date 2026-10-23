// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// Plays a scripted device on the real clock: every wait of the session lasts as long as the fake clock of the script would have advanced.
/// </summary>
/// <remarks>
/// <para>
/// The scripted transport never sleeps: a wait with nothing to read advances the fake clock to the next scheduled output, or by the whole timeout. This wrapper lets the same script run under a
/// session that measures with <see cref="TimeProvider.System"/>: after the inner wait returned, it sleeps for the time the fake clock advanced, so the wall time of an operation is the time of its waits
/// plus the work of the engine. A script whose chunks carry a delay is delayed in real time by the same amount.
/// </para>
/// <para>
/// The wrapper is for measurements. It records every wait when asked to (<see cref="Events"/>), so the same type serves the trace of a session on the fake clock.
/// </para>
/// </remarks>
public sealed class WallClockTransport : IDeviceTransport
{
	private readonly ScriptedDeviceTransport _inner;

	private readonly ManualTimeProvider _script;

	private readonly bool _sleep;

	private readonly List<string> _events = [];

	/// <summary>Initializes a new instance of the <see cref="WallClockTransport"/> class.</summary>
	/// <param name="inner">The scripted device.</param>
	/// <param name="script">The fake clock of the script.</param>
	/// <param name="sleep">Whether a wait also sleeps; <see langword="false"/> keeps the session on the fake clock and only records.</param>
	/// <exception cref="ArgumentNullException"><paramref name="inner"/> or <paramref name="script"/> is <see langword="null"/>.</exception>
	public WallClockTransport(ScriptedDeviceTransport inner, ManualTimeProvider script, bool sleep)
	{
		ArgumentNullException.ThrowIfNull(inner);
		ArgumentNullException.ThrowIfNull(script);

		_inner = inner;
		_script = script;
		_sleep = sleep;
	}

	/// <summary>Gets what happened, in order: the writes, the text read, and the waits with the time each took on the script's clock.</summary>
	public IReadOnlyList<string> Events => _events;

	/// <inheritdoc/>
	public bool IsAlive => _inner.IsAlive;

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);

		_events.Add($"{Stamp()} write  {Visible(data)}");
		return _inner.WriteAsync(data, cancellationToken);
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		string text = _inner.ReadAvailable();
		if (text.Length > 0)
		{
			_events.Add($"{Stamp()} read   {Visible(text)}");
		}

		return text;
	}

	/// <inheritdoc/>
	public async ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		TimeSpan before = _script.Elapsed;
		bool arrived = await _inner.WaitForDataAsync(timeout, cancellationToken).ConfigureAwait(false);
		TimeSpan passed = _script.Elapsed - before;
		_events.Add(string.Create(CultureInfo.InvariantCulture, $"{before.TotalMilliseconds,7:0} wait   {timeout.TotalMilliseconds:0} ms -> {arrived} (+{passed.TotalMilliseconds:0} ms)"));
		if (_sleep && passed > TimeSpan.Zero)
		{
			await Task.Delay(passed, cancellationToken).ConfigureAwait(false);
		}

		return arrived;
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _inner.DisposeAsync();

	private string Stamp() => string.Create(CultureInfo.InvariantCulture, $"{_script.Elapsed.TotalMilliseconds,7:0}");

	private static string Visible(string text) =>
		text.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\u001b", "\\e", StringComparison.Ordinal);
}
