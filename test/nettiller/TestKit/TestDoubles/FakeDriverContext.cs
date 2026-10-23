// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A scripted <see cref="DriverContext"/> that records what a hook does and answers its reads from a queue, to drive a hook without a device.
/// </summary>
/// <remarks>The class proves that the contract can be implemented from outside the engine: it derives from the public abstract class and uses only public members.</remarks>
public sealed class FakeDriverContext : DriverContext
{
	private readonly Queue<DriverReadResult> _reads;

	/// <summary>Initializes a new instance of the <see cref="FakeDriverContext"/> class.</summary>
	/// <param name="descriptor">The descriptor to report.</param>
	/// <param name="reads">The results of the reads, in order.</param>
	/// <exception cref="ArgumentNullException"><paramref name="descriptor"/> or <paramref name="reads"/> is <see langword="null"/>.</exception>
	public FakeDriverContext(PlatformDescriptor descriptor, params IEnumerable<DriverReadResult> reads)
	{
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentNullException.ThrowIfNull(reads);

		Descriptor = descriptor;
		_reads = new Queue<DriverReadResult>(reads);
	}

	/// <summary>Gets what the hook did, in order, as <c>kind:text</c> entries (<c>line</c>, <c>raw</c>, <c>secret</c>).</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Actions { get; } = [];

	/// <summary>Gets the read requests the hook made, in order.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<DriverRead> Requests { get; } = [];

	/// <inheritdoc/>
	public override PlatformDescriptor Descriptor { get; }

	/// <inheritdoc/>
	public override TimeProvider TimeProvider { get; } = new ManualTimeProvider();

	/// <inheritdoc/>
	public override ILogger Logger { get; } = NullLogger.Instance;

	/// <inheritdoc/>
	public override string CurrentPrompt { get; } = "router#";

	/// <inheritdoc/>
	public override PlatformMode Mode { get; } = PlatformMode.Enable;

	/// <inheritdoc/>
	public override string BasePrompt { get; } = "router";

	/// <inheritdoc/>
	public override PlatformMode InitialMode { get; } = PlatformMode.Enable;

	/// <inheritdoc/>
	public override ValueTask<PlatformMode> ProbePromptAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Actions.Add("probe");
		return ValueTask.FromResult(Mode);
	}

	/// <inheritdoc/>
	public override ValueTask<PlatformMode> RebasePromptAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Actions.Add("rebase");
		return ValueTask.FromResult(Mode);
	}

	/// <inheritdoc/>
	public override ValueTask WriteLineAsync(string line, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Actions.Add($"line:{line}");
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public override ValueTask WriteAsync(string text, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Actions.Add($"raw:{text}");
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public override ValueTask WriteSecretAsync(DriverSecret secret, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Actions.Add($"secret:{secret}");
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public override ValueTask<DriverReadResult> ReadUntilAsync(DriverRead request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		Requests.Add(request);
		return ValueTask.FromResult(_reads.Dequeue());
	}
}
