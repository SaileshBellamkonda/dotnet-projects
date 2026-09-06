// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// What the facilities of a lease report about themselves, without any text a plugin or a device supplied.
/// </summary>
/// <remarks>
/// <para>
/// The client turns the two events into log entries; a test records them. An argument is the bounded type name of an exception (see <see cref="DeviceExceptionSanitizer"/>), never its message.
/// </para>
/// </remarks>
internal interface ICapabilityEvents
{
	/// <summary>Gets the observer that ignores every event.</summary>
	/// <value>The shared instance.</value>
	static ICapabilityEvents None { get; } = new NullEvents();

	/// <summary>A provider failed while it was asked for a facility.</summary>
	/// <param name="exceptionType">The bounded type name of the failure.</param>
	void ProviderFailed(string exceptionType);

	/// <summary>A facility failed to dispose, or did not finish within the close bound, when its lease ended.</summary>
	/// <param name="exceptionType">The bounded type name of the failure, or a fixed word when the dispose was abandoned.</param>
	void FacilityDisposeFailed(string exceptionType);

	private sealed class NullEvents : ICapabilityEvents
	{
		public void ProviderFailed(string exceptionType)
		{
		}

		public void FacilityDisposeFailed(string exceptionType)
		{
		}
	}
}
