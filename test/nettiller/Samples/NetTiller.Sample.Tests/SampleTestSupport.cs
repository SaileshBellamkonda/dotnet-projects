// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The shared steps of the tests that open the sample transport directly: a request, an open transport, and a read that waits for text.
/// </summary>
internal static class SampleTestSupport
{
	// The defaults of the request: the constants of the library are not public, the documentation of the request names the values.
	private const int DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH = 16 * 1024 * 1024;

	private static readonly TimeSpan _defaultCloseLimit = TimeSpan.FromSeconds(10);

	/// <summary>The longest a test waits for something that must happen; waits end as soon as the condition holds, so this only bounds a failure.</summary>
	internal static readonly TimeSpan Arrival = TimeSpan.FromSeconds(30);

	/// <summary>Creates a request for the sample transport.</summary>
	/// <param name="encoding">The encoding of the request, or <see langword="null"/> for UTF-8.</param>
	/// <param name="maxBufferedOutputLength">The limit of buffered output, or <see langword="null"/> for the default of the request.</param>
	/// <param name="closeLimit">The close limit, or <see langword="null"/> for the default of the request.</param>
	/// <returns>The request.</returns>
	internal static DeviceTransportRequest Request(Encoding? encoding = null, int? maxBufferedOutputLength = null, TimeSpan? closeLimit = null) => new()
	{
		Host = SampleTransportContractHarness.HOST,
		Port = SampleTransportContractHarness.PORT,
		DeviceType = SampleNames.DEVICE_TYPE,
		Encoding = encoding ?? Encoding.UTF8,
		MaxBufferedOutputLength = maxBufferedOutputLength ?? DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH,
		SessionCloseTimeout = closeLimit ?? _defaultCloseLimit,
	};

	/// <summary>Opens a transport to a device.</summary>
	/// <param name="device">The device.</param>
	/// <param name="request">The request, or <see langword="null"/> for <see cref="Request"/> with its defaults.</param>
	/// <returns>The open transport.</returns>
	internal static async Task<IDeviceTransport> OpenAsync(LoopbackDevice device, DeviceTransportRequest? request = null) =>
		await new SampleTransportFactory(device).CreateAsync(request ?? Request(), TestContext.Current.CancellationToken);

	/// <summary>Reads from a transport the way the session engine does, until the text read so far satisfies a condition.</summary>
	/// <param name="transport">The transport.</param>
	/// <param name="isComplete">The condition on everything read so far.</param>
	/// <returns>Everything that was read.</returns>
	/// <exception cref="TimeoutException">The condition did not hold within <see cref="Arrival"/>.</exception>
	internal static async Task<string> ReadUntilAsync(IDeviceTransport transport, Func<string, bool> isComplete)
	{
		StringBuilder text = new();
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		deadline.CancelAfter(Arrival);
		while (!isComplete(text.ToString()))
		{
			_ = text.Append(transport.ReadAvailable());
			if (isComplete(text.ToString()))
			{
				break;
			}

			if (!await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), deadline.Token) && deadline.IsCancellationRequested)
			{
				throw new TimeoutException($"The text read so far did not satisfy the condition: '{text}'.");
			}
		}

		return text.ToString();
	}

	/// <summary>Waits in real time until a condition holds.</summary>
	/// <param name="condition">The condition.</param>
	/// <returns><see langword="true"/> when the condition held within <see cref="Arrival"/>.</returns>
	internal static async Task<bool> PollAsync(Func<bool> condition)
	{
		long start = Stopwatch.GetTimestamp();
		while (!condition())
		{
			if (Stopwatch.GetElapsedTime(start) >= Arrival)
			{
				return condition();
			}

			await Task.Delay(TimeSpan.FromMilliseconds(10), TestContext.Current.CancellationToken);
		}

		return true;
	}
}
