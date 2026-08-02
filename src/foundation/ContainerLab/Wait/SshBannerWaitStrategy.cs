// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.ContainerLab.Wait;

/// <summary>
/// Readiness check that succeeds once a real SSH identification string is read back from the node's published endpoint.
/// </summary>
/// <remarks>
/// <para>
/// Per RFC 4253 section 4.2, every SSH server sends an identification line shaped <c>SSH-&lt;protoversion&gt;-&lt;softwareversion&gt; ...\r\n</c> (for example
/// <c>SSH-2.0-OpenSSH_10.3</c>) as the first thing it writes after accepting a connection. This strategy opens a TCP connection and reads only far enough to
/// recognize the literal ASCII bytes <c>SSH-</c> at the start of a line — it does not parse or require a specific protocol or software version, since
/// that string varies across SSH server implementations and versions.
/// </para>
/// <para>
/// This is the recommended default wait strategy for any containerlab node reachable over SSH — most nodes worth testing against — because it observes a real
/// application-level signal from the node itself, unlike <see cref="TcpPortOpenWaitStrategy"/>, which can be fooled by Docker's own port-forwarding proxy
/// accepting a connection before anything is actually listening behind it.
/// </para>
/// <para>
/// The read is bounded on two axes so a node that accepts the connection but never sends a banner cannot hang a caller forever: <see cref="ReadTimeout"/>
/// bounds the total wall-clock time spent connecting and reading, and the read is capped at a few kilobytes and a handful of lines. A single line longer than
/// <see cref="MAX_BANNER_LINE_BYTES"/> bytes, the maximum identification line length RFC 4253 itself permits, is not an identification line. Any bound exhausting
/// before a line that starts with <c>SSH-</c> arrives is reported as not-ready.
/// </para>
/// <para>
/// RFC 4253 section 4.2 lets a server send other text lines before the identification line, so lines that do not start with <c>SSH-</c> are skipped, up to 20 of them,
/// instead of failing the probe.
/// </para>
/// </remarks>
/// <seealso cref="TcpPortOpenWaitStrategy"/>
/// <seealso cref="IContainerLabWaitStrategy"/>
public sealed class SshBannerWaitStrategy : IContainerLabWaitStrategy
{
	/// <summary>The maximum number of bytes read while looking for the identification line, matching RFC 4253's own maximum line length.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention.")]
	public const int MAX_BANNER_LINE_BYTES = 255;

	/// <summary>The maximum number of bytes read in total while looking for the identification line, including any text lines that precede it.</summary>
	private const int MAX_BANNER_BYTES = 4096;

	/// <summary>The maximum number of text lines accepted before the identification line.</summary>
	private const int MAX_TEXT_LINES_BEFORE_BANNER = 20;

	private static readonly TimeSpan _defaultReadTimeout = TimeSpan.FromSeconds(5);
	private static readonly byte[] _bannerPrefix = "SSH-"u8.ToArray();

	/// <summary>
	/// Initializes a new instance of the <see cref="SshBannerWaitStrategy"/> class.
	/// </summary>
	/// <param name="readTimeout">The maximum time to spend connecting and reading the identification line, or <see langword="null"/> to use the 5-second default.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="readTimeout"/> is zero or negative.</exception>
	/// <remarks>
	/// This bound is independent of, and typically much shorter than, any overall timeout a caller applies through
	/// <see cref="ContainerLabWaitStrategyExtensions.WaitUntilReadyAsync"/> — it exists so a single probe attempt cannot itself hang indefinitely.
	/// </remarks>
	public SshBannerWaitStrategy(TimeSpan? readTimeout = null)
	{
		if (readTimeout is { } value && value <= TimeSpan.Zero)
		{
			throw new ArgumentOutOfRangeException(nameof(readTimeout), value, "The read timeout must be positive.");
		}

		ReadTimeout = readTimeout ?? _defaultReadTimeout;
	}

	/// <summary>Gets the maximum time this instance spends connecting and reading the identification line on a single probe.</summary>
	/// <value>A positive <see cref="TimeSpan"/>. Defaults to 5 seconds.</value>
	public TimeSpan ReadTimeout { get; }

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoint"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter, in addition to the independent
	/// <see cref="ReadTimeout"/> bound described on the class.
	/// </para>
	/// <para>
	/// A connection refused or reset by the remote host (including a reset while the banner is being read, which surfaces as an <see cref="IOException"/>), or <see cref="ReadTimeout"/> elapsing before a complete line arrives, is reported as not-ready
	/// (<see langword="false"/>) rather than as a thrown exception, so a caller that polls this method in a loop does not need its own try/catch around each
	/// attempt. Cancellation requested through <paramref name="cancellationToken"/> itself still propagates as <see cref="OperationCanceledException"/>.
	/// </para>
	/// </remarks>
	[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The 'await using NetworkStream' declaration's implicit DisposeAsync cannot be configured without routing it through IAsyncDisposable.ConfigureAwait(bool), which would change the declared variable's type away from NetworkStream and break every ReadAsync call below that needs it.")]
	public async Task<bool> IsReadyAsync(ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(endpoint);

		using CancellationTokenSource timeoutCts = new(ReadTimeout);
		using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

		try
		{
			using TcpClient client = new();
			await client.ConnectAsync(endpoint.Host, endpoint.Port, linkedCts.Token).ConfigureAwait(false);

			await using NetworkStream stream = client.GetStream();
			byte[] buffer = new byte[MAX_BANNER_BYTES];
			int filled = 0;
			int lineStart = 0;
			int textLines = 0;

			while (filled < buffer.Length)
			{
				int read = await stream.ReadAsync(buffer.AsMemory(filled, buffer.Length - filled), linkedCts.Token).ConfigureAwait(false);
				if (read == 0)
				{
					return false;
				}

				filled += read;

				// Examine every line that is now complete: an SSH server may send text lines before its identification line (RFC 4253 section 4.2).
				int newlineIndex;
				while ((newlineIndex = Array.IndexOf(buffer, (byte)'\n', lineStart, filled - lineStart)) >= 0)
				{
					if (StartsWithBannerPrefix(buffer.AsSpan(lineStart, newlineIndex - lineStart)))
					{
						return true;
					}

					textLines++;
					if (textLines >= MAX_TEXT_LINES_BEFORE_BANNER)
					{
						return false;
					}

					lineStart = newlineIndex + 1;
				}

				// A single line longer than the identification line limit cannot be an identification line and would only grow the buffer.
				if (filled - lineStart > MAX_BANNER_LINE_BYTES)
				{
					return false;
				}
			}

			return false;
		}
		catch (Exception exception) when (exception is SocketException or IOException)
		{
			return false;
		}
		catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			return false;
		}
	}

	private static bool StartsWithBannerPrefix(ReadOnlySpan<byte> line) =>
		line.Length >= _bannerPrefix.Length && line[.._bannerPrefix.Length].SequenceEqual(_bannerPrefix);
}
