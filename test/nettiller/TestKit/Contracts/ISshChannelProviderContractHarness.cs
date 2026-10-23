// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// What an implementation of <see cref="ISshChannelProvider"/> supplies to <see cref="SshChannelProviderContractScenarios"/>: a way to open the provider on a live connection to a device that
/// the scenarios can ask to run commands.
/// </summary>
/// <remarks>
/// A harness is created for one scenario and disposed after it. It states what the device can do through <see cref="ISshChannelContractDevice"/> (a device that has no separate standard error
/// returns <see langword="null"/> from the command that needs one) and what the provider can open through <see cref="ISshChannelProvider.Capabilities"/>, which the scenarios read.
/// </remarks>
public interface ISshChannelProviderContractHarness : IAsyncDisposable
{
	/// <summary>Opens a connection to the device and returns the provider of its channels.</summary>
	/// <param name="maxConcurrentChannels">The channel budget the connection is configured with, the interactive shell included; the provider reports it in <see cref="SshChannelCapabilities.MaxConcurrentChannels"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the open session.</returns>
	ValueTask<ISshChannelProviderContractSession> OpenAsync(int maxConcurrentChannels, CancellationToken cancellationToken);
}
