// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The transport factory of the tests that look at the connection guard: it refuses the credentials the way a device does, as often as a script says, and otherwise connects through the sample factory to the loopback device.
/// </summary>
/// <remarks>
/// <para>
/// The loopback device has no login, so it never refuses anything; this factory stands in for a device that does. The script is a list of answers, one for each request that reaches the factory, in order: <see langword="true"/>
/// refuses the credentials (a <see cref="DeviceAuthenticationException"/> with <see cref="DeviceAuthenticationException.IsDeviceRefusal"/> set, which is what a login that the device refused raises), <see langword="false"/> connects.
/// A request after the end of the script connects. Nothing depends on time: what a test sees is a function of the order of its calls.
/// </para>
/// </remarks>
/// <param name="inner">The sample factory that makes the connections the script lets through.</param>
/// <param name="script">The answer to each request, in order: <see langword="true"/> to refuse the credentials.</param>
internal sealed class ScriptedRefusalFactory(SampleTransportFactory inner, params IReadOnlyList<bool> script) : IDeviceTransportFactory
{
	private readonly Lock _sync = new();

	private int _requests;

	/// <summary>Gets the number of requests that reached the factory, whatever became of them.</summary>
	/// <value>Zero until a client asks for a transport.</value>
	internal int Requests
	{
		get
		{
			lock (_sync)
			{
				return _requests;
			}
		}
	}

	/// <inheritdoc/>
	public string Name => inner.Name;

	/// <inheritdoc/>
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		bool refuse;
		lock (_sync)
		{
			refuse = _requests < script.Count && script[_requests];
			_requests++;
		}

		return refuse
			? throw new DeviceAuthenticationException("The device refused the credentials.") { IsDeviceRefusal = true }
			: inner.CreateAsync(request, cancellationToken);
	}
}
