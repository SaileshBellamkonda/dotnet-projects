// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The shared steps of the transport scenarios: opening a session, reading as the session engine does, and waiting for the peer.
/// </summary>
internal static class TransportContractSupport
{
	/// <summary>The longest a scenario waits for something that must happen; waits end as soon as the condition holds, so this only bounds a failure.</summary>
	internal static readonly TimeSpan Arrival = TimeSpan.FromSeconds(30);

	/// <summary>How long a call that the contract says returns at once may take.</summary>
	internal static readonly TimeSpan AtOnce = TimeSpan.FromSeconds(1);

	/// <summary>How long a pending wait may take to be released by a close.</summary>
	internal static readonly TimeSpan Release = TimeSpan.FromSeconds(10);

	/// <summary>The margin added to a close limit before a dispose counts as unbounded.</summary>
	internal static readonly TimeSpan CloseMargin = TimeSpan.FromSeconds(5);

	/// <summary>The long timeout of a wait that is expected to be ended by something else.</summary>
	internal static readonly TimeSpan Forever = TimeSpan.FromMinutes(5);

	/// <summary>Opens a session on the harness.</summary>
	/// <param name="harness">The harness.</param>
	/// <param name="cancellationToken">A token that abandons the open.</param>
	/// <param name="maxBufferedChars">The limit the transport is opened with, or <see langword="null"/> for its default.</param>
	/// <returns>The open session; its teardown does not throw.</returns>
	internal static async ValueTask<ITransportContractSession> OpenAsync(ITransportContractHarness harness, CancellationToken cancellationToken, int? maxBufferedChars = null) =>
		new GuardedTransportContractSession(await harness.OpenAsync(new TransportContractOptions { MaxBufferedChars = maxBufferedChars }, cancellationToken).ConfigureAwait(false));

	/// <summary>Writes to the transport and fails the scenario when the write does not complete: a write that never returns would otherwise hang the test run.</summary>
	/// <param name="session">The session.</param>
	/// <param name="text">The text to write.</param>
	/// <param name="cancellationToken">A token that abandons the write.</param>
	/// <returns>A task that completes when the write has completed.</returns>
	internal static Task WriteAsync(ITransportContractSession session, string text, CancellationToken cancellationToken) =>
		ContractCheck.CompletesWithinAsync(session.Transport.WriteAsync(text, cancellationToken).AsTask(), Arrival, "WriteAsync", cancellationToken);

	/// <summary>Waits for data on the transport and fails the scenario when the wait outlasts its timeout by far: a wait that ignores its timeout would otherwise hang the test run.</summary>
	/// <param name="session">The session.</param>
	/// <param name="timeout">The timeout of the wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The result of <see cref="IDeviceTransport.WaitForDataAsync"/>.</returns>
	internal static Task<bool> WaitForDataAsync(ITransportContractSession session, TimeSpan timeout, CancellationToken cancellationToken) =>
		ContractCheck.CompletesWithinAsync(session.Transport.WaitForDataAsync(timeout, cancellationToken).AsTask(), timeout + Arrival, $"WaitForDataAsync with a timeout of {timeout.TotalMilliseconds:0} ms", cancellationToken);

	/// <summary>Reads from the transport the way the session engine does, until at least a number of characters have arrived.</summary>
	/// <param name="session">The session.</param>
	/// <param name="length">The number of characters to wait for.</param>
	/// <param name="subject">What is read, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>Everything that was read; it can be longer than <paramref name="length"/>.</returns>
	/// <exception cref="ContractViolationException">The characters did not arrive in time.</exception>
	internal static async Task<string> ReadAtLeastAsync(ITransportContractSession session, int length, string subject, CancellationToken cancellationToken)
	{
		StringBuilder text = new();
		long start = session.TimeProvider.GetTimestamp();
		TimeSpan slice = TimeSpan.FromSeconds(1);
		while (text.Length < length)
		{
			string chunk = session.Transport.ReadAvailable();
			if (chunk.Length > 0)
			{
				_ = text.Append(chunk);
				continue;
			}

			TimeSpan remaining = Arrival - session.TimeProvider.GetElapsedTime(start);
			if (remaining <= TimeSpan.Zero)
			{
				throw ContractCheck.Fail($"{subject}: {text.Length} of {length} characters arrived within {Arrival.TotalSeconds:0} s.");
			}

			_ = await WaitForDataAsync(session, remaining < slice ? remaining : slice, cancellationToken).ConfigureAwait(false);
		}

		return text.ToString();
	}

	/// <summary>Asserts that the peer received exactly a text from the transport.</summary>
	/// <param name="harness">The harness, which says whether the transport ends the lines it writes itself.</param>
	/// <param name="session">The session.</param>
	/// <param name="expected">The text the transport was asked to write.</param>
	/// <param name="subject">What was written, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the text was received and equal.</returns>
	internal static async Task ExpectPeerReceivedAsync(ITransportContractHarness harness, ITransportContractSession session, string expected, string subject, CancellationToken cancellationToken)
	{
		string onTheWire = OnTheWire(harness, expected);
		string received = await session.Peer.WaitForReceivedAsync(onTheWire.Length, Arrival, cancellationToken).ConfigureAwait(false);
		ContractCheck.EqualText(onTheWire, received, subject);
	}

	/// <summary>Gets the text the device receives when the transport is asked to write a text.</summary>
	/// <param name="harness">The harness, which says whether the transport ends the lines it writes itself.</param>
	/// <param name="written">The text the transport was asked to write.</param>
	/// <returns><paramref name="written"/>, or, for a transport that ends lines itself (<see cref="TransportContractCapabilities.EndsLinesWithCarriageReturn"/>), the text with each line feed that no carriage return precedes written as a carriage return and a line feed.</returns>
	internal static string OnTheWire(ITransportContractHarness harness, string written)
	{
		if (!harness.Capabilities.EndsLinesWithCarriageReturn)
		{
			return written;
		}

		StringBuilder wire = new(written.Length + 8);
		for (int index = 0; index < written.Length; index++)
		{
			if (written[index] == '\n' && (index == 0 || written[index - 1] != '\r'))
			{
				_ = wire.Append('\r');
			}

			_ = wire.Append(written[index]);
		}

		return wire.ToString();
	}

	/// <summary>Waits in real time until a condition holds.</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="timeout">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns><see langword="true"/> when the condition held in time.</returns>
	internal static async Task<bool> PollAsync(Func<bool> condition, TimeSpan timeout, CancellationToken cancellationToken)
	{
		DateTime end = DateTime.UtcNow + timeout;
		while (!condition())
		{
			if (DateTime.UtcNow >= end)
			{
				return condition();
			}

			await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken).ConfigureAwait(false);
		}

		return true;
	}

	/// <summary>Returns the transport as an abortable one, or ends the scenario when the implementation is not abortable.</summary>
	/// <param name="harness">The harness.</param>
	/// <param name="session">The session.</param>
	/// <returns>The abortable transport.</returns>
	/// <exception cref="ContractNotApplicableException">The harness declares the transport not abortable.</exception>
	/// <exception cref="ContractViolationException">The declaration and the transport disagree.</exception>
	internal static IAbortableTransport RequireAbortable(ITransportContractHarness harness, ITransportContractSession session)
	{
		bool implements = session.Transport is IAbortableTransport;
		if (harness.Capabilities.IsAbortable != implements)
		{
			throw ContractCheck.Fail($"The harness declares IsAbortable = {harness.Capabilities.IsAbortable}, but the transport {(implements ? "implements" : "does not implement")} IAbortableTransport.");
		}

		return session.Transport as IAbortableTransport ?? throw ContractCheck.NotApplicable("The transport is not abortable (IAbortableTransport).");
	}

	/// <summary>Builds the text that fills the flow control of a stalled peer.</summary>
	/// <returns>A text of 256 KiB.</returns>
	internal static string StallPayload() => new('s', 256 * 1024);

	/// <summary>
	/// Writes to a transport whose peer has stopped reading until one write does not complete, which is the write that is blocked on flow control.
	/// </summary>
	/// <param name="session">The session, whose peer has paused reading.</param>
	/// <param name="cancellationToken">A token that abandons the writing.</param>
	/// <returns>The write that is blocked.</returns>
	/// <exception cref="ContractNotApplicableException">No write blocked, so the peer cannot be stalled by this harness.</exception>
	internal static async Task<Task> BlockAWriteAsync(ITransportContractSession session, CancellationToken cancellationToken)
	{
		string payload = StallPayload();
		for (int i = 0; i < 400; i++)
		{
			Task write = session.Transport.WriteAsync(payload, cancellationToken).AsTask();
			try
			{
				await write.WaitAsync(TimeSpan.FromMilliseconds(400), cancellationToken).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				return write;
			}
		}

		throw ContractCheck.NotApplicable("Writing 100 MiB to a peer that stopped reading never blocked, so the harness cannot stall the peer.");
	}
}
