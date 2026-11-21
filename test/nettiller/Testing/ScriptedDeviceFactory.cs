// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A transport factory whose connections end at a scripted device: a prompt, and for <c>show version</c> the lines a test gives it. It remembers the request of every connection.
/// </summary>
/// <param name="name">The name of the factory: the key of the protocol it stands under.</param>
/// <param name="time">The fake clock that the scripted device advances while it is waited on.</param>
/// <param name="outputLines">The lines the device prints for <c>show version</c>.</param>
internal sealed class ScriptedDeviceFactory(string name, ManualTimeProvider time, params IEnumerable<string> outputLines) : IDeviceTransportFactory
{
	/// <summary>The prompt of the scripted device.</summary>
	internal const string PROMPT = "router#";

	private readonly Lock _gate = new();

	private readonly List<DeviceTransportRequest> _requests = [];

	private readonly List<CancellationToken> _tokens = [];

	/// <inheritdoc/>
	public string Name => name;

	/// <summary>Gets the request of every connection that was asked for, in order.</summary>
	/// <value>One entry for each call to <see cref="CreateAsync"/> so far.</value>
	internal IReadOnlyList<DeviceTransportRequest> Requests
	{
		get
		{
			lock (_gate)
			{
				return [.. _requests];
			}
		}
	}

	/// <summary>Gets the token of every connection that was asked for, in order.</summary>
	/// <value>One entry for each call to <see cref="CreateAsync"/> so far.</value>
	internal IReadOnlyList<CancellationToken> Tokens
	{
		get
		{
			lock (_gate)
			{
				return [.. _tokens];
			}
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		lock (_gate)
		{
			_requests.Add(request);
			_tokens.Add(cancellationToken);
		}

		ScriptedDeviceTransport transport = new(time, PROMPT);
		_ = transport.Emit(PROMPT).Command("show version", outputLines);
		return ValueTask.FromResult<IDeviceTransport>(transport);
	}
}
